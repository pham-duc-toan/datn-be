using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Reco.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Crowd.Reco.Infrastructure.Persistence
{
    /// <summary>Mot thay doi bo dem cua MOT labeler (gom nhieu hanh vi cung the thi cong don truoc khi ghi).</summary>
    public sealed class CongBoDem
    {
        public required Guid UserId { get; init; }

        public required string Loai { get; init; }

        public required string Ma { get; init; }

        public required double WA { get; init; }

        public required double WB { get; init; }
    }

    /// <summary>
    /// Ghi / doc ho so so thich labeler_profile (MOT dong moi labeler — Q5-B, G9). Cong mot lo:
    ///   1. gom thay doi theo nguoi; doi (loai, ma) → chi so the (TuDienThe, the da gop → the dich);
    ///   2. tao dong rong cho nguoi chua co (ON CONFLICT DO NOTHING);
    ///   3. khoa cac dong FOR UPDATE theo thu tu user_id (hai lo cung cham nhieu nguoi khong khoa cheo → khong deadlock);
    ///   4. giai ma, quen dan ca ho so + cong (HoSoNhiPhan.Cong — cung cong thuc BoDem.Cong cua bang cu), ma hoa, ghi.
    /// Nhieu instance / consumer cung cong mot nguoi: lan sau cho lan truoc commit roi doc ban moi → khong mat lan nao.
    /// Chay trong transaction dang mo (consumer: cung transaction voi processed_events); chua co thi tu mo.
    /// </summary>
    public static class BoDemStore
    {
        private const string SqlTaoDong = @"
INSERT INTO labeler_profile (user_id, counters, updated_at, version)
SELECT u, ''::bytea, @luc, 0 FROM unnest(@users) AS t(u)
ON CONFLICT (user_id) DO NOTHING";

        private const string SqlKhoa = @"
SELECT user_id, counters, updated_at, version FROM labeler_profile
WHERE user_id = ANY({0}) ORDER BY user_id FOR UPDATE";

        private const string SqlGhi = @"
UPDATE labeler_profile p SET counters = t.c, updated_at = t.u, version = p.version + 1
FROM unnest(@users, @counters, @updated) AS t(id, c, u)
WHERE p.user_id = t.id";

        /// <summary>Cong mot lo thay doi. Tra ve danh sach user bi doi (de xoa cache Redis).</summary>
        public static async Task<IReadOnlyCollection<Guid>> CongAsync(
            RecoDbContext db, TuDienThe tuDien, IEnumerable<CongBoDem> thayDoi, DateTimeOffset luc, double chuKyNgay, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (tuDien == null)
            {
                throw new ArgumentNullException(nameof(tuDien));
            }

            if (thayDoi == null)
            {
                throw new ArgumentNullException(nameof(thayDoi));
            }

            List<CongBoDem> hopLe = thayDoi
                .Where(x => !string.IsNullOrWhiteSpace(x.Ma) && x.Ma.Trim().Length <= 64 && (x.WA != 0 || x.WB != 0))
                .Select(x => new CongBoDem { UserId = x.UserId, Loai = x.Loai, Ma = x.Ma.Trim(), WA = x.WA, WB = x.WB })
                .ToList();
            if (hopLe.Count == 0)
            {
                return Array.Empty<Guid>();
            }

            Dictionary<string, int> chiSo = await tuDien.ChiSoAsync(
                db, hopLe.Select(x => new KeyValuePair<string, string>(x.Loai, x.Ma)), ct);

            // Gom theo nguoi → theo chi so the (the da gop cong thang vao the dich).
            SortedDictionary<Guid, Dictionary<int, CongThe>> theoNguoi = new SortedDictionary<Guid, Dictionary<int, CongThe>>();
            foreach (CongBoDem x in hopLe)
            {
                int i = tuDien.DichCuoi(chiSo[x.Loai + "|" + x.Ma]);
                Dictionary<int, CongThe>? cuaNguoi;
                if (!theoNguoi.TryGetValue(x.UserId, out cuaNguoi))
                {
                    cuaNguoi = new Dictionary<int, CongThe>();
                    theoNguoi[x.UserId] = cuaNguoi;
                }

                CongThe? cu;
                cuaNguoi[i] = cuaNguoi.TryGetValue(i, out cu)
                    ? new CongThe { ChiSo = i, WA = cu.WA + x.WA, WB = cu.WB + x.WB }
                    : new CongThe { ChiSo = i, WA = x.WA, WB = x.WB };
            }

            Guid[] nguoi = theoNguoi.Keys.ToArray();
            IDbContextTransaction? tuMo = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
            try
            {
                await db.Database.ExecuteSqlRawAsync(SqlTaoDong, new object[]
                {
                    new NpgsqlParameter("users", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = nguoi },
                    new NpgsqlParameter("luc", NpgsqlDbType.TimestampTz) { Value = luc.UtcDateTime },
                }, ct);

                List<LabelerProfile> dong = await db.Profiles
                    .FromSqlRaw(SqlKhoa, new NpgsqlParameter("p0", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = nguoi })
                    .AsNoTracking()
                    .ToListAsync(ct);

                List<Guid> ids = new List<Guid>();
                List<byte[]> boDem = new List<byte[]>();
                List<DateTime> moc = new List<DateTime>();
                foreach (LabelerProfile p in dong)
                {
                    Dictionary<int, DemThe> ds = GopTheDaGop(tuDien, HoSoNhiPhan.GiaiMa(p.Counters));
                    DateTimeOffset mocMoi = HoSoNhiPhan.Cong(ds, p.UpdatedAt, theoNguoi[p.UserId].Values, luc, chuKyNgay <= 0 ? 1e9 : chuKyNgay);
                    ids.Add(p.UserId);
                    boDem.Add(HoSoNhiPhan.MaHoa(ds));
                    moc.Add(mocMoi.UtcDateTime);
                }

                await db.Database.ExecuteSqlRawAsync(SqlGhi, new object[]
                {
                    new NpgsqlParameter("users", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() },
                    new NpgsqlParameter("counters", NpgsqlDbType.Array | NpgsqlDbType.Bytea) { Value = boDem.ToArray() },
                    new NpgsqlParameter("updated", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = moc.ToArray() },
                }, ct);

                if (tuMo != null)
                {
                    await tuMo.CommitAsync(ct);
                }
            }
            finally
            {
                if (tuMo != null)
                {
                    await tuMo.DisposeAsync();
                }
            }

            return nguoi;
        }

        /// <summary>Dong ho so goc cua mot labeler (null = chua co hanh vi nao).</summary>
        public static Task<LabelerProfile?> DocDongAsync(RecoDbContext db, Guid userId, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            return db.Profiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        }

        /// <summary>Giai ma ho so (tu CSDL hoac Redis) thanh SoThich theo (loai, ma); bo dem the da gop cong vao the dich.</summary>
        public static async Task<SoThich> SoThichAsync(
            RecoDbContext db, TuDienThe tuDien, byte[] boDem, DateTimeOffset capNhatLuc, CancellationToken ct)
        {
            if (tuDien == null)
            {
                throw new ArgumentNullException(nameof(tuDien));
            }

            SoThich st = new SoThich();
            foreach (KeyValuePair<int, DemThe> x in GopTheDaGop(tuDien, HoSoNhiPhan.GiaiMa(boDem)))
            {
                TenThe? ten = await tuDien.TenAsync(db, x.Key, ct);
                if (ten == null)
                {
                    continue;
                }

                st.Dat(ten.Loai, ten.Ma, new BoDem(Math.Max(0, x.Value.A), Math.Max(0, x.Value.B), capNhatLuc));
            }

            return st;
        }

        /// <summary>Bo dem cua mot labeler doc thang tu CSDL.</summary>
        public static async Task<SoThich> DocAsync(RecoDbContext db, TuDienThe tuDien, Guid userId, CancellationToken ct)
        {
            LabelerProfile? p = await DocDongAsync(db, userId, ct);
            return p == null ? new SoThich() : await SoThichAsync(db, tuDien, p.Counters, p.UpdatedAt, ct);
        }

        /// <summary>
        /// Admin gop the (tag.merged): ghi merged_into cho the cu — O(1), khong quet ho so nao. Luc doc, bo dem the cu
        /// cong vao the dich; lan ghi ke tiep cua tung nguoi luu ban da gop.
        /// </summary>
        public static async Task GopTheAsync(RecoDbContext db, TuDienThe tuDien, string loai, string maCu, string maMoi, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (tuDien == null)
            {
                throw new ArgumentNullException(nameof(tuDien));
            }

            if (string.Equals(maCu, maMoi, StringComparison.Ordinal))
            {
                return;
            }

            Dictionary<string, int> chiSo = await tuDien.ChiSoAsync(db, new KeyValuePair<string, string>[]
            {
                new KeyValuePair<string, string>(loai, maCu),
                new KeyValuePair<string, string>(loai, maMoi),
            }, ct);
            int cu = chiSo[loai + "|" + maCu];
            int moi = chiSo[loai + "|" + maMoi];
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE tag_dictionary SET merged_into = {0} WHERE idx = {1}", new object[] { moi, cu }, ct);
            await tuDien.NapLaiAsync(db, ct);
        }

        private static Dictionary<int, DemThe> GopTheDaGop(TuDienThe tuDien, Dictionary<int, DemThe> ds)
        {
            Dictionary<int, DemThe> kq = new Dictionary<int, DemThe>();
            foreach (KeyValuePair<int, DemThe> x in ds)
            {
                int dich = tuDien.DichCuoi(x.Key);
                DemThe? co;
                if (kq.TryGetValue(dich, out co))
                {
                    co.A = co.A + x.Value.A;
                    co.B = co.B + x.Value.B;
                }
                else
                {
                    kq[dich] = new DemThe(x.Value.A, x.Value.B);
                }
            }

            return kq;
        }
    }
}
