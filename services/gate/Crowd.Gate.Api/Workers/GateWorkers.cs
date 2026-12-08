using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Gate.Api.Services;
using Crowd.Gate.Infrastructure.ClickHouse;
using Crowd.Gate.Infrastructure.Persistence;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Gate.Infrastructure.Source;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Crowd.Gate.Api.Workers
{
    /// <summary>
    /// RELAY cua MOT nhom doc tren Redis Stream gate:events (kien truc 3.54). Hai nhom doc lap:
    ///   - "outbox"     → gate.solved + click.validated vao outbox Postgres (nhan + tien — KHONG bao gio bo);
    ///   - "clickhouse" → dong click_events (thong ke — ClickHouse sap lau thi duoc bo khi stream qua dai).
    /// Truoc 3.54 mot relay lam ca hai theo thu tu outbox → ClickHouse → ACK: ClickHouse sap thi moi giay ghi lai CUNG
    /// mot lo vao outbox (trung event hang loat) va stream phinh vo han. Tach nhom thi nhom nay sap khong keo nhom kia.
    ///
    /// Moi vong:
    ///   1. muc da giao cho CHINH minh ma chua ACK (lo vua loi);
    ///   2. XAUTOCLAIM muc cua consumer khac im lang qua gate.event_claim_idle (pod chet / tien trinh doi ten sau
    ///      khi khoi dong lai — ten consumer = may + PID nen truoc 3.54 muc cua no bi bo roi vinh vien);
    ///   3. muc moi.
    /// Lo loi → thu TUNG muc. Muc van loi trong khi dich (Postgres / ClickHouse) con song — co muc khac cung vong ghi
    /// duoc, hoac kiem tra ket noi thanh cong — va da giao tu gate.event_max_deliveries lan → de rieng sang
    /// gate:events:dead (nhom outbox: them viec can xu ly tay cho admin). Dich sap thi KHONG de rieng gi ca: cho dich
    /// song lai roi ghi tiep, khong mat muc nao.
    /// Giao lai an toan: ben nhan chan trung (ledger theo ClickId, project-svc theo session + mau), ClickHouse
    /// ReplacingMergeTree gop theo click_id.
    /// </summary>
    public abstract class RelayNhomWorker : BackgroundService
    {
        /// <summary>So muc toi da nho so lan loi trong bo nho (chan phinh khi dich loi rat lau).</summary>
        private const int ToiDaDemLoi = 100000;

        private readonly RedisGateStore _redis;
        private readonly ISettings _settings;
        private readonly ILogger _logger;
        private readonly string _nhom;
        private readonly string _tenConsumer = Environment.MachineName + "-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

        /// <summary>So lan xu ly loi cua tung muc trong tien trinh nay (bo sung cho so lan giao cua Redis).</summary>
        private readonly Dictionary<string, int> _demLoi = new Dictionary<string, int>();

        protected RelayNhomWorker(RedisGateStore redis, ISettings settings, ILogger logger, string nhom)
        {
            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _redis = redis;
            _settings = settings;
            _logger = logger;
            _nhom = nhom;
        }

        protected ILogger Logger
        {
            get { return _logger; }
        }

        protected ISettings Settings
        {
            get { return _settings; }
        }

        /// <summary>Viec chuan bi mot lan khi khoi dong (vd tao bang ClickHouse).</summary>
        protected abstract Task KhoiTaoAsync(CancellationToken ct);

        /// <summary>Ghi ca lo vao dich. Nem loi = khong muc nao coi la xong.</summary>
        protected abstract Task GhiAsync(IReadOnlyList<MucSuKien> lo, CancellationToken ct);

        /// <summary>Dich con song khong (nem loi = dang sap).</summary>
        protected abstract Task KiemTraDichAsync(CancellationToken ct);

        /// <summary>Sau khi de rieng mot muc (nhom outbox bao admin; nhom thong ke chi log).</summary>
        protected abstract Task SauKhiDeRiengAsync(MucDocDuoc m, MucSuKien? suKien, string lyDo, CancellationToken ct);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            bool khoiTao = false;
            bool docCuaMinh = true;
            RedisValue conTroNhanLai = "0-0";
            DateTimeOffset lanNhanLaiCuoi = DateTimeOffset.MinValue;

            while (!stoppingToken.IsCancellationRequested)
            {
                int so = 0;
                try
                {
                    if (!khoiTao)
                    {
                        await _redis.KhoiTaoStreamAsync();
                        await KhoiTaoAsync(stoppingToken);
                        khoiTao = true;
                    }

                    int kichLo = _settings.SoNguyen(SettingKeys.GateEventBatchSize);
                    List<MucDocDuoc> lo = new List<MucDocDuoc>();

                    if (docCuaMinh)
                    {
                        lo = await _redis.DocCuaMinhAsync(_nhom, _tenConsumer, kichLo);
                        if (lo.Count == 0)
                        {
                            docCuaMinh = false;
                        }
                    }

                    // XAUTOCLAIM khong can moi vong: muc chi duoc nhan khi da im lang qua gate.event_claim_idle.
                    TimeSpan choNhanLai = _settings.ThoiGian(SettingKeys.GateEventClaimIdle);
                    DateTimeOffset bayGio = DateTimeOffset.UtcNow;
                    if (lo.Count == 0 && bayGio - lanNhanLaiCuoi >= TimeSpan.FromTicks(choNhanLai.Ticks / 2))
                    {
                        KeyValuePair<RedisValue, List<MucDocDuoc>> r = await _redis.NhanLaiAsync(_nhom, _tenConsumer, choNhanLai, conTroNhanLai, kichLo);
                        conTroNhanLai = r.Key.IsNullOrEmpty ? (RedisValue)"0-0" : r.Key;
                        if (conTroNhanLai == "0-0")
                        {
                            // Quet het mot vong danh sach cho — lan sau quet lai tu dau sau nua khoang cho.
                            lanNhanLaiCuoi = bayGio;
                        }

                        lo = r.Value;
                        if (lo.Count > 0)
                        {
                            _logger.LogWarning("Nhom {Nhom}: nhan lai {So} luot bi bo do (consumer cu da dung)", _nhom, lo.Count);
                        }
                    }

                    if (lo.Count == 0)
                    {
                        lo = await _redis.DocMoiAsync(_nhom, _tenConsumer, kichLo);
                    }

                    if (lo.Count > 0 && !await XuLyLoAsync(lo, stoppingToken))
                    {
                        // Con muc chua xong: vong sau doc lai muc cua minh truoc (dem lan loi / cho dich song lai).
                        docCuaMinh = true;
                    }

                    so = lo.Count;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Relay nhom {Nhom} loi — giu nguyen trong stream, thu lai vong sau", _nhom);
                    docCuaMinh = true;
                }

                // Lo day thi lam tiep ngay, khong nghi.
                if (so >= _settings.SoNguyen(SettingKeys.GateEventBatchSize))
                {
                    continue;
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.GateEventFlushInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Tra false neu con muc chua xong (de lai trong danh sach cho cua consumer nay).</summary>
        private async Task<bool> XuLyLoAsync(List<MucDocDuoc> lo, CancellationToken ct)
        {
            bool xongHet = true;
            List<RedisValue> xong = new List<RedisValue>();
            List<MucDocDuoc> mucTot = new List<MucDocDuoc>();
            List<MucSuKien> suKien = new List<MucSuKien>();

            foreach (MucDocDuoc m in lo)
            {
                if (m.DaBiXoa)
                {
                    // Bi don khoi stream khi qua gioi han (chi xay ra voi nhom thong ke) — khong con gi de ghi.
                    xong.Add(m.Id);
                    continue;
                }

                MucSuKien? s = SuKienCong.Doc(m.SuKien, m.KetCuc, m.Nhan);
                if (s == null)
                {
                    // Noi dung hong: ghi lai bao nhieu lan cung hong — de rieng ngay.
                    await DeRiengAsync(m, null, "Noi dung muc khong doc duoc", ct);
                    continue;
                }

                mucTot.Add(m);
                suKien.Add(s);
            }

            if (suKien.Count > 0)
            {
                try
                {
                    await GhiAsync(suKien, ct);
                    foreach (MucDocDuoc m in mucTot)
                    {
                        xong.Add(m.Id);
                        _demLoi.Remove(m.Id.ToString());
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    _logger.LogWarning(ex, "Nhom {Nhom}: ghi lo {So} luot loi — thu tung luot", _nhom, suKien.Count);
                    xongHet = await XuLyTungMucAsync(mucTot, suKien, xong, ct);
                }
            }

            await _redis.XacNhanAsync(_nhom, xong);
            return xongHet;
        }

        private async Task<bool> XuLyTungMucAsync(List<MucDocDuoc> mucTot, List<MucSuKien> suKien, List<RedisValue> xong, CancellationToken ct)
        {
            bool coMucGhiDuoc = false;
            List<int> loi = new List<int>();
            Dictionary<int, string> lyDo = new Dictionary<int, string>();

            for (int i = 0; i < mucTot.Count; i++)
            {
                try
                {
                    await GhiAsync(new List<MucSuKien> { suKien[i] }, ct);
                    xong.Add(mucTot[i].Id);
                    _demLoi.Remove(mucTot[i].Id.ToString());
                    coMucGhiDuoc = true;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    loi.Add(i);
                    lyDo[i] = ex.GetType().Name + ": " + ex.Message;
                }
            }

            if (loi.Count == 0)
            {
                return true;
            }

            // Phan biet "muc nay loi" voi "dich dang sap": khong muc nao ghi duoc thi hoi thang dich.
            bool dichSong = coMucGhiDuoc;
            if (!dichSong)
            {
                try
                {
                    await KiemTraDichAsync(ct);
                    dichSong = true;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    _logger.LogWarning(ex, "Nhom {Nhom}: dich dang loi — giu {So} luot trong stream, ghi lai khi dich song", _nhom, loi.Count);
                    return false;
                }
            }

            bool conCho = false;
            int toiDa = _settings.SoNguyen(SettingKeys.GateEventMaxDeliveries);
            if (_demLoi.Count > ToiDaDemLoi)
            {
                _demLoi.Clear();
            }

            foreach (int i in loi)
            {
                string id = mucTot[i].Id.ToString();
                int lan;
                _demLoi.TryGetValue(id, out lan);
                lan++;
                _demLoi[id] = lan;

                if (lan >= toiDa)
                {
                    _demLoi.Remove(id);
                    await DeRiengAsync(mucTot[i], suKien[i], lyDo[i], ct);
                }
                else
                {
                    _logger.LogWarning("Nhom {Nhom}: luot {Id} loi lan {Lan}/{ToiDa} trong khi dich van song: {LyDo}", _nhom, id, lan, toiDa, lyDo[i]);
                    conCho = true;
                }
            }

            return !conCho;
        }

        private async Task DeRiengAsync(MucDocDuoc m, MucSuKien? suKien, string lyDo, CancellationToken ct)
        {
            await _redis.DeRiengAsync(_nhom, m, lyDo);
            _logger.LogError("Nhom {Nhom}: de rieng luot {Id} sang {Stream}: {LyDo}", _nhom, m.Id, RedisGateStore.StreamHong, lyDo);
            await SauKhiDeRiengAsync(m, suKien, lyDo, ct);
        }
    }

    /// <summary>Nhom "outbox": nhan (gate.solved) + tien (click.validated) vao outbox — mot transaction cho ca lo.</summary>
    public sealed class OutboxRelayWorker : RelayNhomWorker
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public OutboxRelayWorker(IServiceScopeFactory scopeFactory, RedisGateStore redis, ISettings settings, ILogger<OutboxRelayWorker> logger)
            : base(redis, settings, logger, RedisGateStore.NhomOutbox)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            _scopeFactory = scopeFactory;
        }

        protected override Task KhoiTaoAsync(CancellationToken ct)
        {
            return Task.CompletedTask;
        }

        protected override async Task GhiAsync(IReadOnlyList<MucSuKien> lo, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                GateDbContext db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
                GateEventPublisher events = scope.ServiceProvider.GetRequiredService<GateEventPublisher>();

                foreach (MucSuKien m in lo)
                {
                    if (m.Solved != null && m.Solved.Labels.Count > 0)
                    {
                        events.PhatHeThong(m.Solved);
                    }

                    if (m.Click != null)
                    {
                        events.PhatHeThong(m.Click);
                    }
                }

                await db.SaveChangesAsync(ct);
            }
        }

        protected override async Task KiemTraDichAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                GateDbContext db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
                await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
            }
        }

        /// <summary>
        /// Luot co nhan / tien ma khong ghi duoc → viec can xu ly tay cho admin. Ma viec co dinh theo muc stream: de rieng
        /// lai (vd hai pod cung de) khong thanh hai viec.
        /// </summary>
        protected override async Task SauKhiDeRiengAsync(MucDocDuoc m, MucSuKien? suKien, string lyDo, CancellationToken ct)
        {
            bool coTien = suKien != null && suKien.Click != null;
            bool coNhan = suKien != null && suKien.Solved != null && suKien.Solved.Labels.Count > 0;
            if (suKien != null && !coTien && !coNhan)
            {
                // Luot khong mang nhan / tien (luot xem, luot truot): mat chi la mot dong thong ke — khong lam phien admin.
                return;
            }

            Guid maViec = MaViec("luot_vuot_link_khong_ghi_duoc:" + m.Id.ToString());
            string moTa = suKien == null
                ? "Một lượt khách vượt link có nội dung không đọc được nên không ghi được vào hệ thống và đã được để riêng để tra soát. Chưa rõ lượt này có nhãn hay tiền của người chia sẻ hay không."
                : "Một lượt khách vượt link không ghi được vào hệ thống sau nhiều lần thử nên đã được để riêng để tra soát.";
            if (suKien != null)
            {
                moTa += " Lượt diễn ra lúc " + GioVietNam(suKien.Row.At) + ".";
                if (coNhan)
                {
                    moTa += " Lượt này có " + suKien.Solved!.Labels.Count.ToString(CultureInfo.InvariantCulture) + " nhãn khách đã gán chưa được lưu vào dự án.";
                }

                if (coTien)
                {
                    moTa += " Người chia sẻ link chưa được cộng " + Tien(suKien.Click!.SharerAmountVnd) + " cho lượt này.";
                }
            }

            moTa += " Báo đội kỹ thuật kiểm tra rồi ghi lại lượt này; ghi lại nhiều lần không bị cộng tiền trùng.";

            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                GateDbContext db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
                GateEventPublisher events = scope.ServiceProvider.GetRequiredService<GateEventPublisher>();
                events.PhatHeThong(new ManualActionRequired
                {
                    ActionId = maViec,
                    Kind = "luot_vuot_link_khong_ghi_duoc",
                    Title = "Một lượt vượt link chưa ghi được nhãn hoặc tiền",
                    Description = moTa,
                    ProjectId = suKien == null ? null : suKien.Row.ProjectId,
                    UserId = suKien == null ? null : suKien.Row.OwnerId,
                    AmountVnd = coTien ? suKien!.Click!.SharerAmountVnd : null,
                    SourceEventType = "gate.events",
                    SourceEventId = maViec,
                });
                await db.SaveChangesAsync(ct);
            }
        }

        /// <summary>Ma co dinh theo noi dung (kieu UUID v5 tu SHA-256) — cung cach ledger MaCoDinh.</summary>
        private static Guid MaViec(string khoa)
        {
            byte[] bam = SHA256.HashData(Encoding.UTF8.GetBytes(khoa));
            byte[] b = new byte[16];
            Array.Copy(bam, b, 16);
            b[6] = (byte)((b[6] & 0x0F) | 0x50);
            b[8] = (byte)((b[8] & 0x3F) | 0x80);
            return new Guid(b, bigEndian: true);
        }

        private static string GioVietNam(DateTimeOffset t)
        {
            return t.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        private static string Tien(long vnd)
        {
            return vnd.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".", StringComparison.Ordinal) + " đ";
        }
    }

    /// <summary>Nhom "clickhouse": dong click_events cho thong ke nguoi chia se (FS-07).</summary>
    public sealed class ThongKeRelayWorker : RelayNhomWorker
    {
        private readonly ClickStore _clicks;

        public ThongKeRelayWorker(ClickStore clicks, RedisGateStore redis, ISettings settings, ILogger<ThongKeRelayWorker> logger)
            : base(redis, settings, logger, RedisGateStore.NhomThongKe)
        {
            if (clicks == null)
            {
                throw new ArgumentNullException(nameof(clicks));
            }

            _clicks = clicks;
        }

        protected override async Task KhoiTaoAsync(CancellationToken ct)
        {
            await _clicks.TaoBangAsync(ct);
        }

        protected override async Task GhiAsync(IReadOnlyList<MucSuKien> lo, CancellationToken ct)
        {
            await _clicks.GhiAsync(lo.Select(m => m.Row).ToList(), ct);
        }

        protected override async Task KiemTraDichAsync(CancellationToken ct)
        {
            await _clicks.KiemTraAsync(ct);
        }

        protected override Task SauKhiDeRiengAsync(MucDocDuoc m, MucSuKien? suKien, string lyDo, CancellationToken ct)
        {
            // Chi mat mot dong thong ke: log (da log o lop cha), khong tao viec cho admin.
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// DON STREAM gate:events (kien truc 3.54): moi ~10 giay xoa cac muc CA HAI nhom da xong (XTRIM MINID); stream dai
    /// qua gate.event_stream_max (ClickHouse sap lau) thi bo phan thong ke chua ghi — KHONG bao gio bo muc nhom outbox
    /// chua xong. Xoa consumer da chet (moi lan pod khoi dong lai sinh mot ten moi).
    /// Nhieu pod cung don khong sao: XTRIM MINID lap lai la phep idempotent.
    /// </summary>
    public sealed class DonStreamWorker : BackgroundService
    {
        private static readonly TimeSpan ChuKy = TimeSpan.FromSeconds(10);

        /// <summary>Consumer im lang lau the nay ma khong con muc cho → coi la da chet.</summary>
        private static readonly TimeSpan ConsumerChet = TimeSpan.FromHours(1);

        private readonly RedisGateStore _redis;
        private readonly ISettings _settings;
        private readonly ILogger<DonStreamWorker> _logger;

        public DonStreamWorker(RedisGateStore redis, ISettings settings, ILogger<DonStreamWorker> logger)
        {
            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _redis = redis;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            int vong = 0;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(ChuKy, stoppingToken);
                    vong++;

                    long gioiHan = _settings.SoNguyen(SettingKeys.GateEventStreamMax);
                    KetQuaDonDep kq = await _redis.DonStreamAsync(gioiHan);
                    if (kq.BoThongKe)
                    {
                        _logger.LogError(
                            "Stream gate:events dai {Dai} > {GioiHan} (ClickHouse sap lau?) — da bo {Bo} dong thong ke chua ghi; nhan va tien khong bi bo",
                            kq.SoMucTruoc, gioiHan, kq.SoMucBo);
                    }

                    // Consumer chet: 6 phut mot lan la du.
                    if (vong % 36 == 0)
                    {
                        int a = await _redis.XoaConsumerChetAsync(RedisGateStore.NhomOutbox, ConsumerChet);
                        int b = await _redis.XoaConsumerChetAsync(RedisGateStore.NhomThongKe, ConsumerChet);
                        if (a + b > 0)
                        {
                            _logger.LogInformation("Da xoa {So} consumer stream khong con hoat dong", a + b);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Don stream gate:events loi — thu lai vong sau");
                }
            }
        }
    }

    /// <summary>
    /// WARM-UP (kien truc 3.32): nap GateCatalog tu view cua chu du lieu TRUOC khi gate nhan request. Hosted service
    /// khoi dong truoc Kestrel, nen StartAsync chua xong thi cong HTTP chua mo — 1000 request ap vao luc vua khoi dong
    /// khong gap bo nho rong. DB chu chua tra loi thi thu lai mai (log moi lan); tren K8s readinessProbe
    /// (/health/ready) giu pod ngoai load balancer suot luc do, pod cu van phuc vu.
    /// </summary>
    public sealed class CatalogWarmup : IHostedService
    {
        private static readonly TimeSpan ChoThuLai = TimeSpan.FromSeconds(2);

        private readonly GateCatalog _catalog;
        private readonly NguonCongLink _nguon;
        private readonly ILogger<CatalogWarmup> _logger;

        public CatalogWarmup(GateCatalog catalog, NguonCongLink nguon, ILogger<CatalogWarmup> logger)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (nguon == null)
            {
                throw new ArgumentNullException(nameof(nguon));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _catalog = catalog;
            _nguon = nguon;
            _logger = logger;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            int lan = 0;
            while (true)
            {
                lan++;
                try
                {
                    await _catalog.NapLaiAsync(_nguon, cancellationToken);
                    TomTatCatalog t = await _catalog.TomTatAsync();
                    _logger.LogInformation("Cong link san sang: {SoDuAn} du an, {SoLink} link (lan thu {Lan})", t.Projects.Count, t.Links, lan);
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Chua nap duoc du lieu cong link (lan {Lan}) — chua nhan request, thu lai sau {Giay} giay", lan, ChoThuLai.TotalSeconds);
                }

                await Task.Delay(ChoThuLai, cancellationToken);
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Nap lai GateCatalog tu view cua chu du lieu moi gate.cache_refresh_interval (sau warm-up). Nap loi thi giu ban cu —
    /// nhung ban cu qua gate.catalog_max_age thi cong TU NGUNG phuc vu (503) thay vi phat cau / tinh tien theo du lieu cu
    /// (kien truc 3.54).
    /// </summary>
    public sealed class CatalogRefreshWorker : BackgroundService
    {
        private readonly GateCatalog _catalog;
        private readonly NguonCongLink _nguon;
        private readonly ISettings _settings;
        private readonly ILogger<CatalogRefreshWorker> _logger;

        public CatalogRefreshWorker(GateCatalog catalog, NguonCongLink nguon, ISettings settings, ILogger<CatalogRefreshWorker> logger)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (nguon == null)
            {
                throw new ArgumentNullException(nameof(nguon));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _catalog = catalog;
            _nguon = nguon;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.GateCacheRefreshInterval, stoppingToken);
                    await _catalog.NapLaiAsync(_nguon, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Nap lai du lieu cong link loi — giu ban cu trong bo nho toi da gate.catalog_max_age, thu lai vong sau");
                }
            }
        }
    }
}
