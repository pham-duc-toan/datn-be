using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Observability;
using Crowd.Payment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.Payment.Api.Services
{
    /// <summary>
    /// So lieu nghiep vu cua payment-svc (docs/giam-sat-va-k8s.md muc 2.2):
    ///   crowd_deposits_total{provider,result} — lenh nap tien DA CHOT: succeeded (tien da ve, deposit.confirmed) | failed (cong
    ///   bao that bai / bi tu choi / cong loi khi tao lenh) | expired (cho qua payment.deposit_expire_after ma cong khong tra loi).
    /// provider = ten kenh nap (vnpay, zalopay, chuyen khoan thu cong...) — tap huu han. Moi lenh chi dem MOT lan, o luc chot.
    /// </summary>
    public static class PaymentMetrics
    {
        public const string KetQuaSucceeded = "succeeded";
        public const string KetQuaFailed = "failed";
        public const string KetQuaExpired = "expired";

        private static readonly Counter<long> LenhNap = CrowdTelemetry.Meter.CreateCounter<long>(
            "crowd.deposits",
            unit: "{deposit}",
            description: "So lenh nap tien da chot, theo kenh nap va ket qua (succeeded | failed | expired).");

        /// <summary>Cua so doi soat tinh so ngay lech (ngay) — cung mac dinh 30 ngay cua trang doi soat cong cua admin.</summary>
        public const int CuaSoDoiSoatNgay = 30;

        /// <summary>
        /// crowd_reconciliation_mismatch_days{kind="payment"}: so ngay dang LECH (payment ↔ so cai) trong cua so 30 ngay gan nhat.
        /// Doc theo chu ky tu bang gateway_reconciliations (khoa chinh (day, provider): quet khoang vai chuc dong), khong tinh luc scrape.
        /// </summary>
        public static IServiceCollection ThemGaugeDoiSoat(IServiceCollection services)
        {
            services.AddCrowdGauge(
                "crowd.reconciliation.mismatch_days",
                "So ngay dang lech trong cua so doi soat 30 ngay gan nhat.",
                "{day}",
                "kind",
                DocSoNgayLechAsync);
            return services;
        }

        private static async Task<IReadOnlyList<GiaTriGauge>> DocSoNgayLechAsync(IServiceProvider sp, CancellationToken ct)
        {
            PaymentDbContext db = sp.GetRequiredService<PaymentDbContext>();

            // Ngay doi soat tinh theo gio Viet Nam (UTC+7).
            DateOnly homNay = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
            DateOnly tu = homNay.AddDays(-CuaSoDoiSoatNgay + 1);
            int lech = await db.DoiSoatCong.AsNoTracking()
                .CountAsync(x => x.Provider == DoiSoatCongService.TatCa && x.Day >= tu && x.LedgerStatus == "lech", ct)
                .ConfigureAwait(false);
            return new List<GiaTriGauge> { new GiaTriGauge("payment", lech) };
        }

        public static void GhiNap(string provider, string ketQua)
        {
            LenhNap.Add(
                1,
                new KeyValuePair<string, object?>("provider", provider),
                new KeyValuePair<string, object?>("result", ketQua));
        }
    }
}
