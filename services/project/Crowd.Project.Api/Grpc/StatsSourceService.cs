using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Contracts.Grpc.Stats;
using Crowd.Project.Infrastructure.Persistence;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Grpc
{
    /// <summary>
    /// So lieu thong ke ngay cho admin (kien truc 3.57, contracts/grpc/stats/v1/stats_source.proto) — job tong hop cua
    /// admin hoi cac ngay DA QUA, dem THANG tu bang cua project-svc theo ngay gio Viet Nam, moi chi so mot cau quet
    /// khoang index:
    ///   projects_published   projects.published_at                      (ix_projects_publish)
    ///   projects_graded      project_collections.graded_at              (ix_project_collections_da_cham)
    ///   projects_completed   projects.closed_at, status Completed       (ix_projects_hoan_thanh)
    ///   attempts_submitted   attempts.submitted_at                      (ix_attempts_nop)
    ///   appeals_opened       attempts.appealed_at                       (ix_attempts_khieu_nai)
    /// Pham vi: ngay som nhat = ngay publish du an dau tien (bai nop / cham / hoan thanh / khieu nai deu sau publish) —
    /// min tren ix_projects_publish, doc mot dong chi muc.
    /// </summary>
    public sealed class StatsSourceService : StatsSource.StatsSourceBase
    {
        public const string DuAnPublish = "projects_published";
        public const string DuAnDaCham = "projects_graded";
        public const string DuAnHoanThanh = "projects_completed";
        public const string BaiNop = "attempts_submitted";
        public const string KhieuNai = "appeals_opened";

        private readonly ProjectDbContext _db;
        private readonly TimeProvider _clock;

        public StatsSourceService(ProjectDbContext db, TimeProvider clock)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _clock = clock;
        }

        public override async Task<CoverageResponse> GetCoverage(CoverageRequest request, ServerCallContext context)
        {
            DateTime? dau = await _db.Database.SqlQuery<DateTime?>(
                    $@"SELECT min(published_at) AS ""Value"" FROM projects WHERE published_at IS NOT NULL")
                .SingleAsync(context.CancellationToken);
            return new CoverageResponse
            {
                FirstDate = ThongKeNoiBo.NgayHoacRong(ThongKeNoiBo.NgayCuaThoiDiem(dau)),
                ReadyThrough = ThongKeNoiBo.Ngay(ThongKeNoiBo.HomQua(_clock.GetUtcNow())),
            };
        }

        public override async Task<DailyStatsResponse> GetDailyStats(DailyStatsRequest request, ServerCallContext context)
        {
            KhoangThongKe k = ThongKeNoiBo.DocKhoang(request.FromDate, request.ToDate);
            ThongKeNoiBo.KiemDaChot(k, ThongKeNoiBo.HomQua(_clock.GetUtcNow()));
            CancellationToken ct = context.CancellationToken;
            DailyStatsResponse kq = new DailyStatsResponse();

            Them(kq, DuAnPublish, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (published_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM projects WHERE published_at >= {k.TuUtc} AND published_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, DuAnDaCham, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (graded_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM project_collections WHERE graded_at >= {k.TuUtc} AND graded_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, DuAnHoanThanh, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (closed_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM projects WHERE status = 'Completed' AND closed_at >= {k.TuUtc} AND closed_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, BaiNop, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (submitted_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM attempts WHERE submitted_at >= {k.TuUtc} AND submitted_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, KhieuNai, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (appealed_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM attempts WHERE appealed_at >= {k.TuUtc} AND appealed_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            return kq;
        }

        private static void Them(DailyStatsResponse kq, string chiSo, IEnumerable<DemTheoNgay> dong)
        {
            foreach (DemTheoNgay d in dong)
            {
                if (d.So != 0)
                {
                    kq.Metrics.Add(new DailyMetric { Metric = chiSo, Date = ThongKeNoiBo.Ngay(d.Ngay), Value = d.So });
                }
            }
        }
    }
}
