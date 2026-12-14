using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.BuildingBlocks.Persistence.Outbox
{
    /// <summary>Doc so lieu outbox (tach rieng de test thay bang ban gia, khong can Postgres).</summary>
    public interface IOutboxThongKe
    {
        /// <summary>So dong chua gui (bao hoa o <see cref="OutboxThongKePostgres{TDbContext}.TranDem"/>).</summary>
        Task<long> DocSoDongChoGuiAsync(CancellationToken ct);

        /// <summary>Tuoi (giay) cua dong chua gui cu nhat; 0 khi rong.</summary>
        Task<long> DocTuoiDongCuNhatAsync(CancellationToken ct);
    }

    /// <summary>
    /// So lieu outbox doc tu bang outbox cua chinh service.
    ///
    /// Doc RE: cung mot chi muc bo phan ix_outbox_cho_gui (published_at IS NULL) ma dispatcher dung, nen chi quet cac dong
    /// CHUA GUI, khong quet bang. Co TRAN: toi da <see cref="TranDem"/> dong — backlog lon hon thi so bao hoa o tran (da la su co,
    /// khong can dem chinh xac hon), truy van van chay trong vai chuc mili giay. Lenh co han 5 giay.
    /// </summary>
    public sealed class OutboxThongKePostgres<TDbContext> : IOutboxThongKe
        where TDbContext : DbContext
    {
        /// <summary>So dong toi da duyet moi lan do.</summary>
        public const int TranDem = 100000;

        private const int HanLenhGiay = 5;

        private const string SqlDem =
            "SELECT count(*)::bigint AS \"Value\" FROM (SELECT 1 FROM outbox WHERE published_at IS NULL LIMIT 100000) t";

        // Sap theo ix_outbox_cho_gui (next_attempt_at) roi lay occurred_at cu nhat trong tran.
        private const string SqlTuoi =
            "SELECT COALESCE(EXTRACT(EPOCH FROM (now() - min(occurred_at))), 0)::float8 AS \"Value\" " +
            "FROM (SELECT occurred_at FROM outbox WHERE published_at IS NULL ORDER BY next_attempt_at LIMIT 100000) t";

        private readonly TDbContext _db;

        public OutboxThongKePostgres(TDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        public Task<long> DocSoDongChoGuiAsync(CancellationToken ct)
        {
            _db.Database.SetCommandTimeout(HanLenhGiay);
            return _db.Database.SqlQueryRaw<long>(SqlDem).SingleAsync(ct);
        }

        public async Task<long> DocTuoiDongCuNhatAsync(CancellationToken ct)
        {
            _db.Database.SetCommandTimeout(HanLenhGiay);
            double giay = await _db.Database.SqlQueryRaw<double>(SqlTuoi).SingleAsync(ct).ConfigureAwait(false);
            return giay < 0 ? 0 : (long)Math.Floor(giay);
        }
    }

    /// <summary>
    /// Dang ky hai gauge outbox cho Prometheus (docs/giam-sat-va-k8s.md muc 2.2):
    ///   crowd_outbox_pending            so dong chua gui
    ///   crowd_outbox_oldest_age_seconds tuoi dong chua gui cu nhat (0 khi rong)
    /// Nap theo chu ky (CachedGaugeWorker), KHONG chay truy van trong luc Prometheus scrape.
    /// </summary>
    internal static class OutboxGauges
    {
        public static IServiceCollection ThemGauge<TDbContext>(IServiceCollection services)
            where TDbContext : DbContext
        {
            services.AddScoped<IOutboxThongKe, OutboxThongKePostgres<TDbContext>>();
            services.AddCrowdGauge(
                "crowd.outbox.pending",
                "So dong outbox chua gui (bao hoa o 100000).",
                "{message}",
                null,
                DocSoDongAsync);
            services.AddCrowdGauge(
                "crowd.outbox.oldest_age",
                "Tuoi (giay) cua dong outbox chua gui cu nhat; 0 khi rong.",
                "s",
                null,
                DocTuoiAsync);
            return services;
        }

        private static async Task<IReadOnlyList<GiaTriGauge>> DocSoDongAsync(IServiceProvider sp, CancellationToken ct)
        {
            long so = await sp.GetRequiredService<IOutboxThongKe>().DocSoDongChoGuiAsync(ct).ConfigureAwait(false);
            return new List<GiaTriGauge> { new GiaTriGauge(null, so) };
        }

        private static async Task<IReadOnlyList<GiaTriGauge>> DocTuoiAsync(IServiceProvider sp, CancellationToken ct)
        {
            long giay = await sp.GetRequiredService<IOutboxThongKe>().DocTuoiDongCuNhatAsync(ct).ConfigureAwait(false);
            return new List<GiaTriGauge> { new GiaTriGauge(null, giay) };
        }
    }
}
