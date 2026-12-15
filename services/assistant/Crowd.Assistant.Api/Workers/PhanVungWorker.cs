using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Persistence;
using Crowd.Assistant.Api.Services;
using Crowd.BuildingBlocks.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Assistant.Api.Workers
{
    /// <summary>
    /// Don lich su tro chuyen dinh ky (assistant.cleanup_interval): tao phan vung messages hom nay → +3 ngay, bo phan vung
    /// qua assistant.retention_days, xoa cuoc tro chuyen het han theo lo SKIP LOCKED. Nhieu ban cung chay thi mot ban lam
    /// (khoa tu van trong QuanLyPhanVung), ban khac bo luot. Logic nam o <see cref="QuanLyPhanVung"/>.
    /// </summary>
    public sealed class PhanVungWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly QuanLyPhanVung _quanLy;
        private readonly ISettings _settings;
        private readonly ILogger<PhanVungWorker> _logger;

        public PhanVungWorker(IServiceScopeFactory scopeFactory, QuanLyPhanVung quanLy, ISettings settings, ILogger<PhanVungWorker> logger)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (quanLy == null)
            {
                throw new ArgumentNullException(nameof(quanLy));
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
            _quanLy = quanLy;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    KetQuaDonPhanVung? kq = await ChayMotLuotAsync(stoppingToken);
                    if (kq != null && kq.CuocXoa > 0)
                    {
                        _logger.LogInformation("Tro ly: xoa {So} cuoc tro chuyen qua han giu", kq.CuocXoa);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Don phan vung / lich su tro chuyen loi — thu lai vong sau");
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.AssistantCleanupInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Mot luot don (cong khai de test). null = ban khac dang don.</summary>
        public async Task<KetQuaDonPhanVung?> ChayMotLuotAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                AssistantDbContext db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();
                return await _quanLy.ChayLuotAsync(db, ct);
            }
        }
    }
}
