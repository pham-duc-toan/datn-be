using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Contracts.Grpc.Stats;
using Crowd.Identity.Api.Persistence;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Identity.Api.Grpc
{
    /// <summary>
    /// So lieu thong ke ngay cho admin (kien truc 3.57, contracts/grpc/stats/v1/stats_source.proto) — job tong hop cua
    /// admin hoi cac ngay DA QUA, dem THANG tu bang cua identity theo ngay gio Viet Nam, moi chi so mot cau quet khoang index:
    ///   new_users             users.created_at                         (ix_users_tao)
    ///   identities_verified   identity_verifications.reviewed_at, Verified (ix_identity_verifications_da_duyet)
    ///   accounts_blocked      users.blocked_at — tai khoan dang bi khoa LUC TONG HOP, khoa trong ngay do (admin ghi
    ///                         dong cua ngay mot lan, khong sua: mo khoa sau do khong lam doi so da ghi)
    /// Pham vi: ngay som nhat = ngay tao tai khoan dau tien (moi xac minh / khoa deu sau khi co tai khoan) — min tren
    /// ix_users_tao, doc mot dong chi muc.
    /// </summary>
    public sealed class StatsSourceService : StatsSource.StatsSourceBase
    {
        public const string NguoiDungMoi = "new_users";
        public const string DaXacMinh = "identities_verified";
        public const string BiKhoa = "accounts_blocked";

        private readonly IdentityDbContext _db;
        private readonly TimeProvider _clock;

        public StatsSourceService(IdentityDbContext db, TimeProvider clock)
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
            DateTime? dau = await _db.Database.SqlQuery<DateTime?>($@"SELECT min(created_at) AS ""Value"" FROM users")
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

            Them(kq, NguoiDungMoi, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM users WHERE created_at >= {k.TuUtc} AND created_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, DaXacMinh, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (reviewed_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM identity_verifications
                WHERE status = 'Verified' AND reviewed_at >= {k.TuUtc} AND reviewed_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            Them(kq, BiKhoa, await _db.Database.SqlQuery<DemTheoNgay>($@"
                SELECT (blocked_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS ""Ngay"", count(*) AS ""So""
                FROM users WHERE blocked_at >= {k.TuUtc} AND blocked_at < {k.DenUtc}
                GROUP BY 1").ToListAsync(ct));

            return kq;
        }

        /// <summary>Them cac dong khac 0 cua mot chi so vao ket qua.</summary>
        public static void Them(DailyStatsResponse kq, string chiSo, IEnumerable<DemTheoNgay> dong)
        {
            if (kq == null)
            {
                throw new ArgumentNullException(nameof(kq));
            }

            if (dong == null)
            {
                throw new ArgumentNullException(nameof(dong));
            }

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
