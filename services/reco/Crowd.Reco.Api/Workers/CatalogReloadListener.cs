using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Contracts.Project;
using Crowd.Contracts.Tasking;
using Crowd.Reco.Api.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Crowd.Reco.Api.Workers
{
    /// <summary>
    /// Moi ban reco tu nghe cac event lam DOI DANH MUC du an (mo / tam dung / chay lai / huy / dong thu bai) qua queue RIENG
    /// cua ban do (khong dung chung, tu xoa khi ban tat) — cung mau voi ThuHoiPhienListener cua gateway. Nhan event thi chi
    /// DANH DAU nap lai bo nho cua chinh ban nay (CatalogGoiY.YeuCauNapLai); khong xu ly nghiep vu, khong ghi DB nen khong can
    /// ack / chong trung / DLQ — mat tin thi chu ky reco.cache_refresh_interval van keo bo nho ve dung.
    ///
    /// Vi sao khong dung queue canh tranh: moi event chi vao MOT ban, ban kia giu danh muc cu toi het chu ky nap (30 giay) →
    /// du an moi mo khong len dau feed o ban do.
    /// </summary>
    public sealed class CatalogReloadListener : BackgroundService
    {
        private static readonly TimeSpan ChoThuLai = TimeSpan.FromSeconds(10);

        /// <summary>Cac loai event lam doi danh muc (routing key = eventType).</summary>
        public static readonly string[] LoaiSuKien = new string[]
        {
            ProjectPublished.EventType,
            ProjectPaused.EventType,
            ProjectResumed.EventType,
            ProjectCancelled.EventType,
            ProjectCollectionFinished.EventType,
        };

        private readonly INapLaiCatalog _catalog;
        private readonly RabbitMqOptions _rabbit;
        private readonly string _tenQueue;
        private readonly ILogger<CatalogReloadListener> _logger;
        private IConnection? _ketNoi;
        private IChannel? _kenh;

        public CatalogReloadListener(INapLaiCatalog catalog, IOptions<RabbitMqOptions> rabbit, ILogger<CatalogReloadListener> logger)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (rabbit == null)
            {
                throw new ArgumentNullException(nameof(rabbit));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _catalog = catalog;
            _rabbit = rabbit.Value;
            _logger = logger;
            _tenQueue = TenQueueCuaBan(Environment.MachineName, Guid.NewGuid());
        }

        /// <summary>Ten queue rieng cua mot ban: co ten may / pod de nhin RabbitMQ biet ban nao, them ma ngan de khong trung khi khoi dong lai.</summary>
        public static string TenQueueCuaBan(string tenMay, Guid maLanChay)
        {
            if (string.IsNullOrWhiteSpace(tenMay))
            {
                throw new ArgumentException("ten may khong duoc rong", nameof(tenMay));
            }

            string ma = maLanChay.ToString("N");
            return "reco-svc.catalog-refresh." + tenMay.ToLowerInvariant() + "." + ma.AsSpan(0, 8).ToString();
        }

        /// <summary>Routing key nay co lam doi danh muc khong (ham thuan — test duoc).</summary>
        public static bool LamDoiDanhMuc(string? routingKey)
        {
            if (routingKey == null)
            {
                return false;
            }

            return Array.IndexOf(LoaiSuKien, routingKey) >= 0;
        }

        /// <summary>Xu ly mot tin: dung loai thi danh dau nap lai, khac thi bo qua. Tra ve true neu da danh dau.</summary>
        public bool XuLyTin(string? routingKey)
        {
            if (!LamDoiDanhMuc(routingKey))
            {
                return false;
            }

            _catalog.YeuCauNapLai();
            return true;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await NoiVaNgheAsync(stoppingToken);

                    // Da nghe xong: nap lai MOT lan de bu cac event roi vao luc chua nghe (khoi dong / mat ket noi).
                    _catalog.YeuCauNapLai();
                    await Task.Delay(Timeout.Infinite, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Mat ket noi nghe doi danh muc du an, noi lai sau {Giay} giay", ChoThuLai.TotalSeconds);
                    await DongAsync();
                    try
                    {
                        await Task.Delay(ChoThuLai, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }

            await DongAsync();
        }

        private async Task NoiVaNgheAsync(CancellationToken ct)
        {
            ConnectionFactory f = new ConnectionFactory();
            f.HostName = _rabbit.Host;
            f.Port = _rabbit.Port;
            f.UserName = _rabbit.UserName;
            f.Password = _rabbit.Password;
            f.VirtualHost = _rabbit.VirtualHost;

            _ketNoi = await f.CreateConnectionAsync("reco.catalog-refresh", ct);

            // Client tu noi lai khi broker restart; event roi trong luc mat ket noi → nap lai mot lan khi noi lai xong.
            _ketNoi.RecoverySucceededAsync += KhiNoiLaiAsync;

            _kenh = await _ketNoi.CreateChannelAsync(null, ct);
            await _kenh.ExchangeDeclareAsync(_rabbit.Exchange, ExchangeType.Topic, true, false, null, false, false, ct);

            // Queue rieng: khong ben vung, exclusive (chi ket noi nay), tu xoa khi ket noi dong — ban chet thi queue bien mat.
            await _kenh.QueueDeclareAsync(_tenQueue, false, true, true, null, false, false, ct);
            foreach (string loai in LoaiSuKien)
            {
                await _kenh.QueueBindAsync(_tenQueue, _rabbit.Exchange, loai, null, false, ct);
            }

            AsyncEventingBasicConsumer c = new AsyncEventingBasicConsumer(_kenh);
            c.ReceivedAsync += KhiNhanAsync;
            await _kenh.BasicConsumeAsync(_tenQueue, true, c, ct);
            _logger.LogInformation("Reco nghe doi danh muc du an qua queue rieng {Queue}", _tenQueue);
        }

        private Task KhiNhanAsync(object sender, BasicDeliverEventArgs ea)
        {
            XuLyTin(ea.RoutingKey);
            return Task.CompletedTask;
        }

        private Task KhiNoiLaiAsync(object sender, AsyncEventArgs e)
        {
            _catalog.YeuCauNapLai();
            return Task.CompletedTask;
        }

        private async Task DongAsync()
        {
            if (_ketNoi != null)
            {
                _ketNoi.RecoverySucceededAsync -= KhiNoiLaiAsync;
            }

            if (_kenh != null)
            {
                try
                {
                    await _kenh.DisposeAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Dong kenh RabbitMQ loi (bo qua)");
                }

                _kenh = null;
            }

            if (_ketNoi != null)
            {
                try
                {
                    await _ketNoi.DisposeAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Dong ket noi RabbitMQ loi (bo qua)");
                }

                _ketNoi = null;
            }
        }
    }
}
