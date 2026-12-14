using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Payment.Api.Workers
{
    /// <summary>
    /// Doi soat lenh nap qua cong (VD-M-09): IPN co the lac (cong goi luc payment dang khoi dong lai,
    /// mang loi, dev chay localhost cong khong goi vao duoc). Moi payment.deposit_reconcile_interval,
    /// lenh Pending qua payment.deposit_lookup_after duoc HOI NGUOC cong; qua payment.deposit_expire_after
    /// ma van chua tra thi danh dau het han. Logic nam o DepositService.DoiSoatAsync.
    ///
    /// Chay nhieu instance payment (kiem-nhieu-ban 5.7): MOI VONG giu khoa tu van tren payment_db (nhu DoiSoatCongService) —
    /// chi mot ban hoi cong thanh toan, ban kia bo vong. Truoc day hai ban cung doc danh sach lenh cho va cung goi cong
    /// (gap doi han muc API cua cong, log loi nhieu). Ve TIEN khong doi: chot thanh cong van co RowVersion + UNIQUE(provider,
    /// provider_txn_id), nen neu khoa het giua chung va hai ban cung chot thi mot ben thua va bo qua.
    /// </summary>
    public sealed class DepositReconcileWorker : BackgroundService
    {
        /// <summary>Khoa tu van tren payment_db (bang khoa o docs/kien-truc-backend.md 3.77; 3480011 la khoa doi soat cong).</summary>
        public const long KhoaDoiSoat = 3_480_012;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ISettings _settings;
        private readonly ILogger<DepositReconcileWorker> _logger;

        public DepositReconcileWorker(IServiceScopeFactory scopeFactory, ISettings settings, ILogger<DepositReconcileWorker> logger)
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

        /// <summary>
        /// Mot vong duoi khoa tu van: ban khac dang doi soat thi bo vong (tra null, khong goi cong); lay duoc khoa thi chay
        /// <paramref name="doiSoat"/> roi nha khoa, tra so lenh da chot.
        /// </summary>
        public async Task<int?> ChayVongAsync(Func<Task<int>> doiSoat, CancellationToken ct)
        {
            string chuoiKetNoi;
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                chuoiKetNoi = scope.ServiceProvider.GetRequiredService<PaymentDbContext>().Database.GetConnectionString()
                    ?? throw new InvalidOperationException("Thieu ConnectionStrings:PaymentDb.");
            }

            await using (KhoaTuVan? khoa = await KhoaTuVan.ThuLayAsync(chuoiKetNoi, KhoaDoiSoat, ct))
            {
                if (khoa == null)
                {
                    return null;
                }

                return await doiSoat();
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    int? daChot = await ChayVongAsync(async () =>
                    {
                        using (IServiceScope scope = _scopeFactory.CreateScope())
                        {
                            DepositService service = scope.ServiceProvider.GetRequiredService<DepositService>();
                            return await service.DoiSoatAsync(stoppingToken);
                        }
                    }, stoppingToken);
                    if (daChot.HasValue && daChot.Value > 0)
                    {
                        _logger.LogInformation("Doi soat lenh nap: chot {SoLenh} lenh", daChot.Value);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "DepositReconcileWorker loi, thu lai vong sau");
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.PaymentDepositReconcileInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
