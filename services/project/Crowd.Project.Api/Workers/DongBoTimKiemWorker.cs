using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Project.Api.Services;
using Crowd.Project.Infrastructure.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Project.Api.Workers
{
    /// <summary>
    /// Dong bo index tim kiem (kien truc 3.62): lap lai DongBoTimKiemService.MotVongAsync — doc search_sync_queue, ghi Elasticsearch.
    /// Con viec thi lam tiep ngay (vong day 500 dong); het viec thi nghi search.sync_idle. Chua cau hinh Search:Url → ghi canh bao
    /// mot lan va khong chay. Loi (ES sap, CSDL loi) → ghi canh bao MOT lan, thu lai sau; cac dong hang doi tu lui dan, khong bo cuoc.
    /// </summary>
    public sealed class DongBoTimKiemWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ISettings _settings;
        private readonly ILogger<DongBoTimKiemWorker> _logger;

        public DongBoTimKiemWorker(IServiceScopeFactory scopeFactory, ISettings settings, ILogger<DongBoTimKiemWorker> logger)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopeFactory = scopeFactory;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                if (!scope.ServiceProvider.GetRequiredService<IGhiTimKiem>().CoCauHinh)
                {
                    _logger.LogWarning("Chua cau hinh Search:Url — khong dong bo index tim kiem");
                    return;
                }
            }

            bool daBaoLoi = false;
            while (!stoppingToken.IsCancellationRequested)
            {
                bool conViec = false;
                try
                {
                    KetQuaVongDongBo kq;
                    using (IServiceScope scope = _scopeFactory.CreateScope())
                    {
                        DongBoTimKiemService dongBo = scope.ServiceProvider.GetRequiredService<DongBoTimKiemService>();
                        kq = await dongBo.MotVongAsync(stoppingToken);
                    }

                    conViec = kq.DaNhan >= DongBoTimKiemService.SoDongMoiVong;
                    if (daBaoLoi)
                    {
                        _logger.LogInformation("Dong bo tim kiem chay lai binh thuong");
                        daBaoLoi = false;
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!daBaoLoi)
                    {
                        _logger.LogWarning(ex, "Dong bo index tim kiem loi — cac dong hang doi lui dan, thu lai sau");
                        daBaoLoi = true;
                    }
                }

                if (!conViec)
                {
                    try
                    {
                        await ChoTheoSetting.ChoAsync(_settings, SettingKeys.SearchSyncIdle, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
    }
}
