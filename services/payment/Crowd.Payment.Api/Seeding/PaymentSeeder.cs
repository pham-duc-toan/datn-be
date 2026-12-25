using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Infrastructure.Persistence;
using Crowd.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Payment.Api.Seeding
{
    /// <summary>
    /// Seed lenh nap chuyen khoan ngan hang cua kich ban:
    ///   - biz1: 2.000.000d DA CHUYEN, admin DA DUYET — khop lan chuyen nap tien ma ledger-svc seed.
    ///   - biz2: 1.000.000d CHUA CHUYEN — de test bao "da chuyen" va admin duyet.
    ///
    /// Di qua PaymentIntent.TaoChuyenKhoan + BaoDaChuyen + DuyetChuyenKhoan nhu luong that, nhung
    /// KHONG phat deposit.confirmed: ledger-svc da tu seed phan tien cua no.
    /// </summary>
    public sealed class PaymentSeeder
    {
        private readonly PaymentDbContext _db;
        private readonly TimeProvider _clock;
        private readonly ILogger<PaymentSeeder> _logger;
        private readonly ISettings _settings;

        public PaymentSeeder(PaymentDbContext db, TimeProvider clock, ILogger<PaymentSeeder> logger, ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _clock = clock;
            _logger = logger;
        }

        public async Task ChayAsync(CancellationToken ct)
        {
            // Idempotent THEO TUNG LENH NAP: DB cu da co lenh seed thi chi them lenh moi cua kich ban.
            List<Guid> ids = KichBanSeed.Deposits.Select(d => d.IntentId).ToList();
            HashSet<Guid> daCo = new HashSet<Guid>(
                await _db.Intents.Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync(ct));
            int soTao = 0;

            DateTimeOffset bayGio = _clock.GetUtcNow();
            QuyDinhNap quyDinh = new QuyDinhNap
            {
                ToiThieuVnd = _settings.SoLon(SettingKeys.PaymentDepositMinVnd),
                ToiDaVnd = _settings.SoLon(SettingKeys.PaymentDepositMaxVnd),
            };

            foreach (SeedDeposit d in KichBanSeed.Deposits)
            {
                if (daCo.Contains(d.IntentId))
                {
                    continue;
                }

                DateTimeOffset lucTao = bayGio - d.CreatedAgo;

                PaymentIntent lenh = PaymentIntent.TaoChuyenKhoan(d.BusinessId, d.AmountVnd, d.IdempotencyKey, quyDinh, lucTao);
                SeedIds.GanId(lenh, d.IntentId);

                if (d.ProviderTxnId != null)
                {
                    // Nguoi thue bao da chuyen roi admin doi chieu sao ke va duyet. Luc duyet trung luc ledger ghi lan nap
                    // (SeedDeposit.LucThanhCong) — doi soat payment ↔ so cai thay cung mot ngay.
                    lenh.BaoDaChuyen(lucTao + SeedDeposit.BaoDaChuyenSau);
                    lenh.DuyetChuyenKhoan(KichBanSeed.User("admin").Id, d.ProviderTxnId, d.LucThanhCong(bayGio));
                }

                _db.Intents.Add(lenh);
                soTao++;
            }

            if (soTao == 0)
            {
                _logger.LogInformation("Seed payment: da du lenh nap seed — bo qua");
                return;
            }

            SeedOutbox.BoEventChuaGui(_db);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("Seed payment: tao {So} lenh nap", soTao);
        }
    }
}
