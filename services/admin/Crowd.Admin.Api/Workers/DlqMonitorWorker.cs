using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Persistence;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Admin.Api.Workers
{
    /// <summary>
    /// Canh bao do sau DLQ (VD-D-06, dieu kien bat buoc cua VD-D-12): moi ops.dlq_check_interval doc so message
    /// cua moi queue qua RabbitMQ management API; DLQ (ten ket thuc ".dlq") co tu ops.dlq_alert_threshold
    /// message → log Warning + phat ops.dlq_alert (notification-svc gui email toi ops.alert_email). Nhac lai
    /// sau ops.alert_repeat neu van chua xu ly; DLQ ve 0 thi quen trang thai. Khong doc duoc management API
    /// thi log Error (RabbitMQ sap thi moi service khac cung dang bao loi). Khong con API / the "Tinh trang he thong"
    /// cho admin (kien truc 3.74): doi ky thuat nhan email va xem chi tiet o RabbitMQ management / Kibana.
    ///
    /// Nhieu ban admin (kiem-nhieu-ban 5.9): MOI vong giu khoa tu van tren admin_db — chi mot ban hoi RabbitMQ va gui
    /// email; trang thai "da bao" nam o bang dlq_alert_state (khong o RAM) nen ban kia o vong sau, hay pod moi sau khi
    /// cuon chieu, KHONG bao lai ngay. Email theo so ban admin → khong con.
    /// </summary>
    public sealed class DlqMonitorWorker : BackgroundService
    {
        /// <summary>Khoa tu van tren admin_db: mot ban kiem tra DLQ moi vong (bang khoa o docs/kien-truc-backend.md 3.77).</summary>
        public const long KhoaKiemTra = 3_570_011;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHttpClientFactory _http;
        private readonly RabbitMqOptions _rabbit;
        private readonly string _url;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<DlqMonitorWorker> _logger;

        public DlqMonitorWorker(
            IServiceScopeFactory scopeFactory,
            IHttpClientFactory http,
            IOptions<RabbitMqOptions> rabbit,
            IConfiguration configuration,
            ISettings settings,
            TimeProvider clock,
            ILogger<DlqMonitorWorker> logger)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (http == null)
            {
                throw new ArgumentNullException(nameof(http));
            }

            if (rabbit == null)
            {
                throw new ArgumentNullException(nameof(rabbit));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopeFactory = scopeFactory;
            _http = http;
            _rabbit = rabbit.Value;
            _url = configuration["RabbitMqManagement:Url"] ?? ("http://" + _rabbit.Host + ":15672");
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await KiemTraAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Khong doc duoc RabbitMQ management API ({Url}) — khong biet DLQ co message hay khong", _url);
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.OpsDlqCheckInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task KiemTraAsync(CancellationToken ct)
        {
            await ChayVongAsync(() => DocDlqTuRabbitAsync(ct), ct);
        }

        /// <summary>
        /// Mot vong kiem tra duoi KHOA TU VAN tren admin_db: ban khac dang kiem tra thi bo vong nay (tra false, khong hoi RabbitMQ);
        /// ban lay duoc khoa lay danh sach DLQ (layDlq), bao, ghi nho trang thai va tra true.
        /// </summary>
        public async Task<bool> ChayVongAsync(Func<Task<List<KeyValuePair<string, long>>>> layDlq, CancellationToken ct)
        {
            string chuoiKetNoi;
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                chuoiKetNoi = scope.ServiceProvider.GetRequiredService<AdminDbContext>().Database.GetConnectionString()
                    ?? throw new InvalidOperationException("Thieu ConnectionStrings:AdminDb.");
            }

            await using (KhoaTuVan? khoa = await KhoaTuVan.ThuLayAsync(chuoiKetNoi, KhoaKiemTra, ct))
            {
                if (khoa == null)
                {
                    return false;
                }

                List<KeyValuePair<string, long>> dlq = await layDlq();
                await CanhBaoAsync(dlq, _clock.GetUtcNow(), ct);
                return true;
            }
        }

        private async Task<List<KeyValuePair<string, long>>> DocDlqTuRabbitAsync(CancellationToken ct)
        {
            HttpClient http = _http.CreateClient("rabbitmq-management");
            string vhost = Uri.EscapeDataString(string.IsNullOrEmpty(_rabbit.VirtualHost) ? "/" : _rabbit.VirtualHost);
            using (HttpRequestMessage yc = new HttpRequestMessage(HttpMethod.Get, _url.TrimEnd('/') + "/api/queues/" + vhost + "?columns=name,messages"))
            {
                yc.Headers.Authorization = new AuthenticationHeaderValue(
                    "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(_rabbit.UserName + ":" + _rabbit.Password)));
                using (HttpResponseMessage r = await http.SendAsync(yc, ct))
                {
                    r.EnsureSuccessStatusCode();
                    return DocDlq(await r.Content.ReadAsStringAsync(ct));
                }
            }
        }

        /// <summary>JSON /api/queues → (ten DLQ, so message), DLQ nhieu message nhat truoc. Ham thuan — test duoc.</summary>
        public static List<KeyValuePair<string, long>> DocDlq(string json)
        {
            List<KeyValuePair<string, long>> ra = new List<KeyValuePair<string, long>>();
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                foreach (JsonElement q in doc.RootElement.EnumerateArray())
                {
                    string? ten = q.GetProperty("name").GetString();
                    if (ten == null || !ten.EndsWith(".dlq", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    JsonElement so;
                    long n = q.TryGetProperty("messages", out so) && so.ValueKind == JsonValueKind.Number ? so.GetInt64() : 0;
                    ra.Add(new KeyValuePair<string, long>(ten, n));
                }
            }

            return ra.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
        }

        /// <summary>Ket qua quyet dinh cua mot vong: DLQ can bao (kem so message) va DLQ can quen trang thai.</summary>
        public sealed class QuyetDinhBao
        {
            public List<KeyValuePair<string, long>> CanBao { get; } = new List<KeyValuePair<string, long>>();

            public List<string> CanQuen { get; } = new List<string>();
        }

        /// <summary>
        /// Ham thuan — test duoc. daBao = trang thai da luu (queue → lan bao gan nhat). DLQ duoi nguong hoac khong con trong
        /// danh sach → quen (de loi tai dien duoc bao lai); tu nguong tro len: chua bao, hoac lan bao truoc da qua nhacLai
        /// → bao.
        /// </summary>
        public static QuyetDinhBao QuyetDinh(
            IReadOnlyList<KeyValuePair<string, long>> dlq, IReadOnlyDictionary<string, DateTimeOffset> daBao, DateTimeOffset bayGio, int nguong, TimeSpan nhacLai)
        {
            if (dlq == null)
            {
                throw new ArgumentNullException(nameof(dlq));
            }

            if (daBao == null)
            {
                throw new ArgumentNullException(nameof(daBao));
            }

            QuyetDinhBao ra = new QuyetDinhBao();
            HashSet<string> conDay = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, long> q in dlq)
            {
                if (q.Value < nguong)
                {
                    continue;
                }

                conDay.Add(q.Key);
                DateTimeOffset lanTruoc;
                if (daBao.TryGetValue(q.Key, out lanTruoc) && bayGio - lanTruoc < nhacLai)
                {
                    continue;
                }

                ra.CanBao.Add(q);
            }

            foreach (string ten in daBao.Keys)
            {
                if (!conDay.Contains(ten))
                {
                    ra.CanQuen.Add(ten);
                }
            }

            return ra;
        }

        /// <summary>Bao theo trang thai da luu trong bang dlq_alert_state; goi duoi khoa (xem ChayVongAsync).</summary>
        public async Task CanhBaoAsync(List<KeyValuePair<string, long>> dlq, DateTimeOffset bayGio, CancellationToken ct)
        {
            int nguong = _settings.SoNguyen(SettingKeys.OpsDlqAlertThreshold);
            TimeSpan nhacLai = _settings.ThoiGian(SettingKeys.OpsAlertRepeat);

            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                AdminDbContext db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
                IOutboxWriter outbox = scope.ServiceProvider.GetRequiredService<IOutboxWriter>();

                Dictionary<string, DlqCanhBao> daLuu = await db.DlqCanhBaos.ToDictionaryAsync(x => x.Queue, StringComparer.Ordinal, ct);
                Dictionary<string, DateTimeOffset> daBao = daLuu.ToDictionary(x => x.Key, x => x.Value.AlertedAt, StringComparer.Ordinal);
                QuyetDinhBao qd = QuyetDinh(dlq, daBao, bayGio, nguong, nhacLai);

                foreach (string ten in qd.CanQuen)
                {
                    db.DlqCanhBaos.Remove(daLuu[ten]);
                }

                Guid correlationId = Guid.CreateVersion7();
                foreach (KeyValuePair<string, long> q in qd.CanBao)
                {
                    DlqCanhBao? dong;
                    if (daLuu.TryGetValue(q.Key, out dong))
                    {
                        dong.BaoLai(q.Value, bayGio);
                    }
                    else
                    {
                        db.DlqCanhBaos.Add(DlqCanhBao.Tao(q.Key, q.Value, bayGio));
                    }

                    _logger.LogWarning("DLQ {Queue} co {So} message (nguong {Nguong}) — can xu ly / dua lai", q.Key, q.Value, nguong);
                    outbox.Enqueue(EventEnvelope.Create(
                        SettingService.Producer, correlationId, new OpsDlqAlert { Queue = q.Key, Depth = q.Value, Threshold = nguong }, null, null));
                }

                // Trang thai "da bao" va su kien (outbox) cung mot transaction: khong bao ma khong ghi nho, khong ghi nho ma khong bao.
                await db.SaveChangesAsync(ct);
            }
        }
    }
}
