using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Project.Api.Services;
using Crowd.Project.Api.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Project.Api.Workers
{
    /// <summary>
    /// COMPENSATION cua saga publish (docs 3.4): du an nam Cho duyet qua 72 gio
    /// ma khong ai duyet thi tu ve Nhap, phat project.returned_to_draft (by = approval_expired) de ledger hoan tien
    /// va notification bao nguoi thue. Khong dong du an: nguoi thue sua roi gui duyet lai duoc.
    ///
    /// Khong co worker nay, tien nguoi thue bi giu vo thoi han chi vi admin
    /// quen — dung loai loi "khong ai phat hien" ma saga can chan.
    /// </summary>
    public sealed class PendingApprovalTimeoutWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ProjectSagaOptions _options;
        private readonly ILogger<PendingApprovalTimeoutWorker> _logger;
        private readonly ISettings _settings;

        public PendingApprovalTimeoutWorker(
            IServiceScopeFactory scopeFactory,
            IOptions<ProjectSagaOptions> options,
            ILogger<PendingApprovalTimeoutWorker> logger,
            ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopeFactory = scopeFactory;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Worker la singleton, ProjectService la scoped — mo scope moi vong.
                    using (IServiceScope scope = _scopeFactory.CreateScope())
                    {
                        ProjectService service = scope.ServiceProvider.GetRequiredService<ProjectService>();
                        int soDaHuy = await service.HuyCacDuAnQuaHanAsync(stoppingToken);

                        if (soDaHuy > 0)
                        {
                            _logger.LogWarning("Da dua {SoDuAn} du an qua han cho duyet ve Nhap", soDaHuy);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Khong de loi giet worker — no chet thi chet IM LANG.
                    _logger.LogError(ex, "Quet du an qua han that bai, thu lai vong sau");
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.ProjectApprovalScanInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
