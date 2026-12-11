using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Crowd.Reco.Infrastructure.Persistence
{
    /// <summary>Ten day du cua mot chi so the.</summary>
    public sealed class TenThe
    {
        public required string Loai { get; init; }

        public required string Ma { get; init; }

        public int? GopVao { get; init; }
    }

    /// <summary>
    /// Ban RAM cua tag_dictionary (vai tram dong — nap ca bang). Thieu the thi them vao CSDL (ON CONFLICT DO NOTHING:
    /// nhieu instance cung them mot the van ra mot chi so) roi nap lai. Nap lai dinh ky (HanNapLai) de instance khac
    /// thay the moi / the vua gop. Singleton, an toan da luong (thay ca bang mot lan, khong sua tai cho).
    /// </summary>
    public sealed class TuDienThe : IDisposable
    {
        public static readonly TimeSpan HanNapLai = TimeSpan.FromSeconds(60);

        private const string SqlThem = @"
INSERT INTO tag_dictionary (kind, code)
SELECT k, c FROM unnest(@kinds, @codes) AS t(k, c)
ON CONFLICT (kind, code) DO NOTHING";

        private readonly TimeProvider _clock;
        private readonly SemaphoreSlim _khoa = new SemaphoreSlim(1, 1);
        private volatile BanTuDien _ban = new BanTuDien(new Dictionary<string, int>(StringComparer.Ordinal), new Dictionary<int, TenThe>(), DateTimeOffset.MinValue);

        public TuDienThe(TimeProvider clock)
        {
            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _clock = clock;
        }

        private sealed class BanTuDien
        {
            public BanTuDien(Dictionary<string, int> theoTen, Dictionary<int, TenThe> theoChiSo, DateTimeOffset napLuc)
            {
                TheoTen = theoTen;
                TheoChiSo = theoChiSo;
                NapLuc = napLuc;
            }

            public Dictionary<string, int> TheoTen { get; }

            public Dictionary<int, TenThe> TheoChiSo { get; }

            public DateTimeOffset NapLuc { get; }
        }

        private static string Khoa(string loai, string ma)
        {
            return loai + "|" + ma;
        }

        /// <summary>Chi so cua tung (loai, ma) — the chua co thi them. Khoa ket qua: "loai|ma".</summary>
        public async Task<Dictionary<string, int>> ChiSoAsync(RecoDbContext db, IEnumerable<KeyValuePair<string, string>> the, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            List<KeyValuePair<string, string>> ds = the.Distinct().ToList();
            await DamBaoMoiAsync(db, ct);
            List<KeyValuePair<string, string>> thieu = ds.Where(x => !_ban.TheoTen.ContainsKey(Khoa(x.Key, x.Value))).ToList();
            if (thieu.Count > 0)
            {
                NpgsqlParameter[] thamSo = new NpgsqlParameter[]
                {
                    new NpgsqlParameter("kinds", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = thieu.Select(x => x.Key).ToArray() },
                    new NpgsqlParameter("codes", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = thieu.Select(x => x.Value).ToArray() },
                };
                await db.Database.ExecuteSqlRawAsync(SqlThem, thamSo, ct);
                await NapLaiAsync(db, ct);
            }

            Dictionary<string, int> kq = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> x in ds)
            {
                string k = Khoa(x.Key, x.Value);
                kq[k] = _ban.TheoTen[k];
            }

            return kq;
        }

        /// <summary>Ten cua mot chi so; chi so la (vua them o instance khac) thi nap lai mot lan.</summary>
        public async Task<TenThe?> TenAsync(RecoDbContext db, int chiSo, CancellationToken ct)
        {
            await DamBaoMoiAsync(db, ct);
            TenThe? t;
            if (_ban.TheoChiSo.TryGetValue(chiSo, out t))
            {
                return t;
            }

            await NapLaiAsync(db, ct);
            return _ban.TheoChiSo.TryGetValue(chiSo, out t) ? t : null;
        }

        /// <summary>The dich cuoi cung sau cac lan gop (the khong bi gop: chinh no).</summary>
        public int DichCuoi(int chiSo)
        {
            int hienTai = chiSo;
            for (int buoc = 0; buoc < 32; buoc++)
            {
                TenThe? t;
                if (!_ban.TheoChiSo.TryGetValue(hienTai, out t) || !t.GopVao.HasValue)
                {
                    return hienTai;
                }

                hienTai = t.GopVao.Value;
            }

            return hienTai;
        }

        public async Task NapLaiAsync(RecoDbContext db, CancellationToken ct)
        {
            await _khoa.WaitAsync(ct);
            try
            {
                List<TagDictionaryEntry> ds = await db.TagDictionary.AsNoTracking().ToListAsync(ct);
                Dictionary<string, int> theoTen = new Dictionary<string, int>(StringComparer.Ordinal);
                Dictionary<int, TenThe> theoChiSo = new Dictionary<int, TenThe>();
                foreach (TagDictionaryEntry e in ds)
                {
                    theoTen[Khoa(e.Kind, e.Code)] = e.Idx;
                    theoChiSo[e.Idx] = new TenThe { Loai = e.Kind, Ma = e.Code, GopVao = e.MergedInto };
                }

                _ban = new BanTuDien(theoTen, theoChiSo, _clock.GetUtcNow());
            }
            finally
            {
                _khoa.Release();
            }
        }

        public void Dispose()
        {
            _khoa.Dispose();
        }

        private async Task DamBaoMoiAsync(RecoDbContext db, CancellationToken ct)
        {
            if (_clock.GetUtcNow() - _ban.NapLuc > HanNapLai)
            {
                await NapLaiAsync(db, ct);
            }
        }
    }
}
