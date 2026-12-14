using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Crowd.Project.Infrastructure.Persistence
{
    /// <summary>Mot dong da nhan tu hang doi: du an can ghi lai + Version luc nhan (xoa dong chi khi Version khong doi).</summary>
    public sealed class DongCanDongBo
    {
        public required Guid ProjectId { get; init; }

        public required long Version { get; init; }
    }

    /// <summary>
    /// Hang doi dong bo index tim kiem (bang search_sync_queue, kien truc 3.62). TOAN BO SQL cua bang nam o day.
    ///
    /// GHI (Ghi): cung transaction voi thay doi nghiep vu — ProjectDbContext.SaveChanges goi, cac duong SQL tho (gop the) goi.
    /// Mot cau INSERT ... ON CONFLICT DO UPDATE: du an da co dong thi tang Version, dat lai Attempts / NextAttemptAt — khong
    /// bao gio lam hong thao tac nghiep vu vi trung khoa.
    ///
    /// DOC (Nhan / Xong / Loi): worker DongBoTimKiemWorker. Nhan bang FOR UPDATE SKIP LOCKED + dat han nhan tam
    /// (NextAttemptAt tuong lai) nen nhieu instance khong lay trung nhau, ban chet thi dong tu den han lai. Xong chi xoa dong
    /// khi Version van la ban da doc: du an doi trong luc dang ghi → Version lech → dong o lai → vong sau ghi lai.
    /// </summary>
    public static class HangDoiTimKiem
    {
        /// <summary>
        /// Duoi cua mot cau lenh dang "WITH d AS (UPDATE projects ... RETURNING id) " + hau to nay: chen cac du an vua bi UPDATE tho
        /// vao hang doi NGAY TRONG CUNG CAU LENH (nguyen tu, cung transaction voi UPDATE). Dung cho duong SQL tho di vong change
        /// tracker (gop the) — SaveChanges khong thay.
        /// </summary>
        public const string HauToChenTuCteD =
            "INSERT INTO search_sync_queue (project_id, version, changed_at, attempts, next_attempt_at) "
            + "SELECT id, 1, now(), 0, NULL FROM d ORDER BY id "
            + "ON CONFLICT (project_id) DO UPDATE SET version = search_sync_queue.version + 1, changed_at = EXCLUDED.changed_at, "
            + "attempts = 0, next_attempt_at = NULL";

        /// <summary>Id duoc xep tang dan: hai transaction cung chen nhieu du an luon khoa cac dong theo cung thu tu (khong deadlock).</summary>
        private static Guid[] SapXep(IEnumerable<Guid> ids)
        {
            return ids.Distinct().OrderBy(x => x).ToArray();
        }

        public static async Task GhiAsync(DbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (ids == null)
            {
                throw new ArgumentNullException(nameof(ids));
            }

            Guid[] mang = SapXep(ids);
            if (mang.Length == 0)
            {
                return;
            }

            await db.Database.ExecuteSqlInterpolatedAsync(
                $@"INSERT INTO search_sync_queue (project_id, version, changed_at, attempts, next_attempt_at)
                   SELECT x, 1, now(), 0, NULL FROM unnest({mang}::uuid[]) AS x ORDER BY x
                   ON CONFLICT (project_id) DO UPDATE
                   SET version = search_sync_queue.version + 1, changed_at = EXCLUDED.changed_at, attempts = 0, next_attempt_at = NULL",
                ct);
        }

        public static void Ghi(DbContext db, IReadOnlyCollection<Guid> ids)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (ids == null)
            {
                throw new ArgumentNullException(nameof(ids));
            }

            Guid[] mang = SapXep(ids);
            if (mang.Length == 0)
            {
                return;
            }

            db.Database.ExecuteSqlInterpolated(
                $@"INSERT INTO search_sync_queue (project_id, version, changed_at, attempts, next_attempt_at)
                   SELECT x, 1, now(), 0, NULL FROM unnest({mang}::uuid[]) AS x ORDER BY x
                   ON CONFLICT (project_id) DO UPDATE
                   SET version = search_sync_queue.version + 1, changed_at = EXCLUDED.changed_at, attempts = 0, next_attempt_at = NULL");
        }

        /// <summary>
        /// Nhan toi da toiDa dong DEN HAN (khong co han hoac han da qua), dat han nhan tam hanNhan de ban khac khong lay trung.
        /// Doc theo chi muc ix_search_sync_queue_den_han (coalesce(next_attempt_at, '-infinity')) — dung o toiDa dong, khong quet bang.
        /// Dieu kien den han lap lai o select ngoai de Postgres kiem lai khi dong vua bi ban khac nhan (READ COMMITTED).
        /// </summary>
        public static async Task<List<DongCanDongBo>> NhanAsync(DbContext db, int toiDa, TimeSpan hanNhan, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            const string sql = @"
WITH chon AS (
    SELECT project_id FROM search_sync_queue
    WHERE coalesce(next_attempt_at, '-infinity'::timestamptz) <= now()
    ORDER BY coalesce(next_attempt_at, '-infinity'::timestamptz), changed_at
    LIMIT @toiDa
    FOR UPDATE SKIP LOCKED)
UPDATE search_sync_queue q
SET next_attempt_at = now() + @hanNhan
FROM chon
WHERE q.project_id = chon.project_id
RETURNING q.project_id, q.version";

            List<DongCanDongBo> kq = new List<DongCanDongBo>();
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                DbConnection ket = db.Database.GetDbConnection();
                await using (DbCommand cmd = ket.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.Transaction = db.Database.CurrentTransaction == null ? null : db.Database.CurrentTransaction.GetDbTransaction();
                    cmd.Parameters.Add(new NpgsqlParameter("toiDa", NpgsqlDbType.Integer) { Value = toiDa });
                    cmd.Parameters.Add(new NpgsqlParameter("hanNhan", NpgsqlDbType.Interval) { Value = hanNhan });
                    await using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            kq.Add(new DongCanDongBo { ProjectId = r.GetGuid(0), Version = r.GetInt64(1) });
                        }
                    }
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }

            return kq;
        }

        /// <summary>Ghi xong: xoa dong NEU Version van la ban da doc. Tra ve so dong da xoa (it hon so dong ghi = co du an doi trong luc ghi).</summary>
        public static async Task<int> XongAsync(DbContext db, IReadOnlyCollection<DongCanDongBo> dong, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (dong == null)
            {
                throw new ArgumentNullException(nameof(dong));
            }

            if (dong.Count == 0)
            {
                return 0;
            }

            List<DongCanDongBo> xep = dong.OrderBy(d => d.ProjectId).ToList();
            Guid[] ids = xep.Select(d => d.ProjectId).ToArray();
            long[] phienBan = xep.Select(d => d.Version).ToArray();
            return await db.Database.ExecuteSqlInterpolatedAsync(
                $@"DELETE FROM search_sync_queue q
                   USING unnest({ids}::uuid[], {phienBan}::bigint[]) AS x(id, ver)
                   WHERE q.project_id = x.id AND q.version = x.ver",
                ct);
        }

        /// <summary>
        /// Ghi loi: tang Attempts, lui NextAttemptAt (5 giay, 10, 20, 40, 80, 160, roi toi da 300 giay = 5 phut) — KHONG bao gio bo cuoc.
        /// Chi dong con dung Version da doc (du an doi trong luc do da duoc dat lai ve "den han ngay", khong ghi de).
        /// </summary>
        public static async Task<int> LoiAsync(DbContext db, IReadOnlyCollection<DongCanDongBo> dong, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (dong == null)
            {
                throw new ArgumentNullException(nameof(dong));
            }

            if (dong.Count == 0)
            {
                return 0;
            }

            List<DongCanDongBo> xep = dong.OrderBy(d => d.ProjectId).ToList();
            Guid[] ids = xep.Select(d => d.ProjectId).ToArray();
            long[] phienBan = xep.Select(d => d.Version).ToArray();
            return await db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE search_sync_queue q
                   SET attempts = q.attempts + 1,
                       next_attempt_at = now() + LEAST(300, 5 * power(2, LEAST(q.attempts, 6))) * interval '1 second'
                   FROM unnest({ids}::uuid[], {phienBan}::bigint[]) AS x(id, ver)
                   WHERE q.project_id = x.id AND q.version = x.ver",
                ct);
        }
    }
}
