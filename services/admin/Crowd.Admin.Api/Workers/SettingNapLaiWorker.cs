using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Admin.Api.Workers
{
    /// <summary>
    /// Nap lai bo nho setting cua CHINH admin-svc tu bang settings moi settings.reload_interval (kien truc 3.32 + 3.77).
    /// Khong co vong nay thi chi ban admin nhan lenh PUT duoc cap nhat (SettingService.DoiAsync → store.ApDung): ban kia
    /// van chay nguong cu (vd ops.dlq_alert_threshold) toi khi khoi dong lai. Service khac khong can — chung doc view
    /// v_settings qua SettingsReloadWorker; admin la chu nen doc thang bang (khong qua role settings_reader).
    /// Nap loi thi giu gia tri dang co, vong sau thu lai.
    /// </summary>
    public sealed class SettingNapLaiWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ISettings _settings;
        private readonly ILogger<SettingNapLaiWorker> _logger;

        public SettingNapLaiWorker(IServiceScopeFactory scopes, ISettings settings, ILogger<SettingNapLaiWorker> logger)
        {
            if (scopes == null)
            {
                throw new ArgumentNullException(nameof(scopes));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopes = scopes;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.SettingsReloadInterval, stoppingToken);
                    await NapMotLanAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Admin: nap lai setting tu bang that bai — giu gia tri dang co, thu lai vong sau");
                }
            }
        }

        /// <summary>Mot lan nap (tach ra de test duoc khong can cho theo chu ky).</summary>
        public async Task NapMotLanAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopes.CreateScope())
            {
                SettingService service = scope.ServiceProvider.GetRequiredService<SettingService>();
                await service.NapVaoBoNhoAsync(ct);
            }
        }
    }
}
