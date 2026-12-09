using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Admin.Api.Workers
{
    /// <summary>
    /// Job tong hop thong ke ngay (FM-09, kien truc 3.57): chay luc 00:00 gio Viet Nam, tong hop MOI ngay da qua chua co
    /// trong admin.thong_ke_ngay (vd 00:00 thu Nam, bang moi toi het thu Hai → tong hop thu Ba va thu Tu). Con ngay chua
    /// du so lieu (ledger chua khep doi soat, mot service khong tra loi) → thu lai sau admin.stats_retry_interval cho toi
    /// khi du. Luc admin-svc khoi dong cung chay mot lan (bu cac ngay lo trong luc tat).
    /// Nhieu ban admin: khoa tu van trong TongHopThongKeService — ban nao lay duoc thi chay.
    /// </summary>
    public sealed class TongHopThongKeWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ThongKeNgayStore _kho;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<TongHopThongKeWorker> _logger;

        public TongHopThongKeWorker(IServiceScopeFactory scopes, ThongKeNgayStore kho, ISettings settings, TimeProvider clock,
            ILogger<TongHopThongKeWorker> logger)
        {
            if (scopes == null)
            {
                throw new ArgumentNullException(nameof(scopes));
            }

            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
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

            _scopes = scopes;
            _kho = kho;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_kho.DaCauHinh)
            {
                _logger.LogWarning("Thong ke ngay: thieu AdminClickHouse:ConnectionString — khong tong hop");
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                bool du = false;
                try
                {
                    using (IServiceScope scope = _scopes.CreateScope())
                    {
                        TongHopThongKeService svc = scope.ServiceProvider.GetRequiredService<TongHopThongKeService>();
                        KetQuaTongHop kq = await svc.TongHopAsync(TongHopThongKeService.BoiJob, stoppingToken);
                        du = kq.DaDu;
                        if (!du)
                        {
                            _logger.LogWarning("Thong ke ngay: chua du — {LyDo} (da toi {Toi})", kq.LyDo, kq.TongHopToi);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Thong ke ngay: tong hop loi — thu lai sau");
                }

                TimeSpan cho = ChoLanSau(_clock.GetUtcNow(), du, _settings.ThoiGian(SettingKeys.AdminStatsRetryInterval));
                try
                {
                    await Task.Delay(cho, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// Cho bao lau toi lan sau: da du → toi 00:00 gio Viet Nam ke tiep; chua du → khoang thu lai (khong qua 00:00 ke
        /// tiep). Ham thuan — test duoc.
        /// </summary>
        public static TimeSpan ChoLanSau(DateTimeOffset bayGio, bool du, TimeSpan thuLai)
        {
            DateOnly homNay = ThongKeNoiBo.NgayVietNam(bayGio);
            DateTimeOffset nuaDem = new DateTimeOffset(homNay.AddDays(1).ToDateTime(TimeOnly.MinValue), ThongKeNoiBo.LechVietNam);
            TimeSpan toiNuaDem = nuaDem - bayGio;
            if (toiNuaDem < TimeSpan.FromSeconds(1))
            {
                toiNuaDem = TimeSpan.FromSeconds(1);
            }

            if (du)
            {
                return toiNuaDem;
            }

            TimeSpan t = thuLai < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : thuLai;
            return t < toiNuaDem ? t : toiNuaDem;
        }
    }
}
