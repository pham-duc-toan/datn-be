using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Observability;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// So lieu nghiep vu cua ledger-svc (docs/giam-sat-va-k8s.md muc 2.2):
    ///   crowd_payouts_total{result}                          — tra thuong cho bai dat khi du an duoc cham xong (project.graded):
    ///                                                           ok (moi bai duoc tra la mot don vi) | error (tra khong duoc — ca ky thuat
    ///                                                           hoac loi he thong; event se duoc bao doi ky thuat / thu lai).
    ///   crowd_reconciliation_mismatch_days{kind="ledger"}    — so ngay dang LECH trong cua so doi soat 30 ngay gan nhat (cung cua so
    ///                                                           voi trang doi soat cua admin). Doc tu ket qua job doi soat tren ClickHouse
    ///                                                           (bang nho, moi ngay mot dong) theo chu ky, KHONG tinh lai luc scrape.
    /// </summary>
    public static class LedgerMetrics
    {
        public const string KetQuaOk = "ok";
        public const string KetQuaError = "error";

        /// <summary>Cua so doi soat tinh so ngay lech (ngay) — cung SoNgayHienThi cua ReconciliationService.</summary>
        public const int CuaSoDoiSoatNgay = 30;

        private static readonly Counter<long> TraThuong = CrowdTelemetry.Meter.CreateCounter<long>(
            "crowd.payouts",
            unit: "{payout}",
            description: "So lan tra thuong cho bai dat, theo ket qua (ok | error).");

        public static void GhiTraThuong(string ketQua, int soLan)
        {
            if (soLan > 0)
            {
                TraThuong.Add(soLan, new KeyValuePair<string, object?>("result", ketQua));
            }
        }

        /// <summary>Dang ky gauge so ngay doi soat lech (kind=ledger).</summary>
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
            SoCaiClickStore kho = sp.GetRequiredService<SoCaiClickStore>();
            List<DongDoiSoat> ngay = await kho.GanNhatAsync(DoiSoatSoCaiService.LoaiNgay, CuaSoDoiSoatNgay, ct).ConfigureAwait(false);
            long lech = 0;
            foreach (DongDoiSoat d in ngay)
            {
                if (d.TrangThai == "lech")
                {
                    lech++;
                }
            }

            return new List<GiaTriGauge> { new GiaTriGauge("ledger", lech) };
        }
    }
}
