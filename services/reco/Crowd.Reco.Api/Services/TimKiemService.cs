using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Reco.Api.Dtos;
using Crowd.Reco.Api.Helpers;
using Crowd.Reco.Domain;
using Crowd.Reco.Infrastructure.Search;

namespace Crowd.Reco.Api.Services
{
    /// <summary>
    /// Tim kiem du an (kien truc 3.62): Elasticsearch tim + loc + dem nhom, reco kiem lai LamDuoc tren anh catalog RAM
    /// (chot chan thu hai — du an vua dong / vua chan chua kip dong bo van khong lot ra), dung the nhu feed.
    /// "Phu hop nhat": 100 ket qua dau nhan nhe voi diem goi y ca nhan — hai nguoi go cung tu khoa thay thu tu hop voi minh.
    /// ES sap → TimKiemKhongSanSangException (controller tra 503); feed khong dung ES nen van chay.
    /// </summary>
    public sealed class TimKiemService
    {
        public const int TrangMacDinh = 20;
        public const int TrangToiDa = 50;

        private readonly EsTimKiem _es;
        private readonly FeedService _feed;
        private readonly CatalogGoiY _catalog;
        private readonly TimeProvider _clock;

        public TimKiemService(EsTimKiem es, FeedService feed, CatalogGoiY catalog, TimeProvider clock)
        {
            if (es == null)
            {
                throw new ArgumentNullException(nameof(es));
            }

            if (feed == null)
            {
                throw new ArgumentNullException(nameof(feed));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _es = es;
            _feed = feed;
            _catalog = catalog;
            _clock = clock;
        }

        public async Task<TimKiemResponse> TimAsync(ClaimsPrincipal user, BoLocTimKiem loc, string? cursor, int pageSize, CancellationToken ct)
        {
            int n = pageSize < 1 ? TrangMacDinh : Math.Min(pageSize, TrangToiDa);
            LabelerGoiY nguoi = await _feed.NguoiTimAsync(user, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            TruyVanTimKiem.ConTroTim? c = TruyVanTimKiem.ConTroTim.Doc(cursor);
            bool trangDau = c == null;
            bool xepCaNhan = loc.Sort == BoLocTimKiem.XepPhuHop && (c == null || c.SauCung == null);

            List<FeedCard> the = new List<FeedCard>();
            string? tiep = null;
            long tong;
            TimKiemNhom? nhom = null;
            int viTriDau = c == null ? 0 : c.ViTri;

            if (xepCaNhan)
            {
                // Mot lan goi ES lay 100 ket qua dau, xep lai ca nhan, cat trang theo vi tri.
                using (JsonDocument d = await _es.TimAsync(
                    TruyVanTimKiem.Dung(loc, nguoi, TruyVanTimKiem.SoXepLaiCaNhan, null, trangDau, bayGio), ct))
                {
                    tong = Tong(d);
                    nhom = trangDau ? Nhom(d) : null;
                    List<KetQuaHit> hits = DocHit(d);
                    List<KeyValuePair<DuAnDaCham, double>> xep = new List<KeyValuePair<DuAnDaCham, double>>();
                    foreach (KetQuaHit h in hits)
                    {
                        DuAnGoiY? p = TimDuAn(h.Id);
                        if (p == null || !DieuKienGoiY.LamDuoc(p, nguoi))
                        {
                            continue;
                        }

                        xep.Add(new KeyValuePair<DuAnDaCham, double>(_feed.ChamChoTimKiem(p, nguoi, bayGio), h.Diem));
                    }

                    double diemMax = xep.Count == 0 ? 0 : xep.Max(x => x.Key.Diem);
                    List<DuAnDaCham> sau = xep
                        .Select(x => new KeyValuePair<DuAnDaCham, double>(x.Key, DiemCuoi(x.Value, x.Key.Diem, diemMax)))
                        .OrderByDescending(x => x.Value)
                        .ThenBy(x => x.Key.DuAn.Id)
                        .Select(x => x.Key)
                        .ToList();

                    int viTri = c == null ? 0 : c.ViTri;
                    foreach (DuAnDaCham x in sau.Skip(viTri).Take(n))
                    {
                        the.Add(_feed.TheTimKiem(x.DuAn, viTriDau + the.Count, x, nguoi));
                    }

                    if (viTri + n < sau.Count)
                    {
                        tiep = new TruyVanTimKiem.ConTroTim { ViTri = viTri + n }.Viet();
                    }
                    else if (hits.Count == TruyVanTimKiem.SoXepLaiCaNhan)
                    {
                        // Qua 100: di tiep theo thu tu ES tu sau ket qua thu 100.
                        tiep = new TruyVanTimKiem.ConTroTim { ViTri = viTriDau + the.Count, SauCung = hits[hits.Count - 1].Sort }.Viet();
                    }
                }
            }
            else
            {
                using (JsonDocument d = await _es.TimAsync(TruyVanTimKiem.Dung(loc, nguoi, n, c == null ? null : c.SauCung, trangDau, bayGio), ct))
                {
                    tong = Tong(d);
                    nhom = trangDau ? Nhom(d) : null;
                    List<KetQuaHit> hits = DocHit(d);
                    foreach (KetQuaHit h in hits)
                    {
                        DuAnGoiY? p = TimDuAn(h.Id);
                        if (p == null || !DieuKienGoiY.LamDuoc(p, nguoi))
                        {
                            continue;
                        }

                        the.Add(_feed.TheTimKiem(p, viTriDau + the.Count, _feed.ChamChoTimKiem(p, nguoi, bayGio), nguoi));
                    }

                    if (hits.Count == n)
                    {
                        tiep = new TruyVanTimKiem.ConTroTim { ViTri = viTriDau + the.Count, SauCung = hits[hits.Count - 1].Sort }.Viet();
                    }
                }
            }

            return new TimKiemResponse
            {
                Items = the,
                NextCursor = tiep,
                Total = tong,
                Facets = nhom,
                RequestId = Guid.CreateVersion7().ToString("N"),
                SessionId = FeedService.TienToPhienTimKiem + Guid.CreateVersion7().ToString("N"),
            };
        }

        /// <summary>Goi y khi dang go (toi da 8 ten du an nguoi nay lam duoc).</summary>
        public async Task<IReadOnlyList<GoiYTen>> GoiYAsync(ClaimsPrincipal user, string? q, CancellationToken ct)
        {
            string s = TruyVanTimKiem.Cat(q);
            if (s.Length == 0)
            {
                return new List<GoiYTen>();
            }

            LabelerGoiY nguoi = await _feed.NguoiTimAsync(user, ct);
            List<GoiYTen> kq = new List<GoiYTen>();
            using (JsonDocument d = await _es.TimAsync(TruyVanTimKiem.GoiY(s, nguoi, _clock.GetUtcNow()), ct))
            {
                foreach (KetQuaHit h in DocHit(d))
                {
                    DuAnGoiY? p = TimDuAn(h.Id);
                    if (p != null && DieuKienGoiY.LamDuoc(p, nguoi))
                    {
                        kq.Add(new GoiYTen { Id = p.Id, Name = p.Name });
                    }
                }
            }

            return kq;
        }

        /// <summary>
        /// Diem cuoi "phu hop nhat": diem lien quan ES × (0,85 + 0,3 × diem ca nhan / diem ca nhan lon nhat) — nhan NHE
        /// (toi da ±15 %): lien quan tu khoa van quyet dinh, ca nhan chi doi thu tu giua cac ket qua gan bang nhau.
        /// </summary>
        public static double DiemCuoi(double diemEs, double diemCaNhan, double diemCaNhanMax)
        {
            double tiLe = diemCaNhanMax > 0 ? Math.Clamp(diemCaNhan / diemCaNhanMax, 0, 1) : 0.5;
            return diemEs * (0.85 + 0.3 * tiLe);
        }

        private DuAnGoiY? TimDuAn(Guid id)
        {
            DuAnGoiY? p;
            return _catalog.Anh.DuAn.TryGetValue(id, out p) ? p : null;
        }

        private sealed class KetQuaHit
        {
            public required Guid Id { get; init; }

            public required double Diem { get; init; }

            public required JsonArray Sort { get; init; }
        }

        private static List<KetQuaHit> DocHit(JsonDocument d)
        {
            List<KetQuaHit> ds = new List<KetQuaHit>();
            foreach (JsonElement h in d.RootElement.GetProperty("hits").GetProperty("hits").EnumerateArray())
            {
                Guid id;
                string? ma = h.GetProperty("_id").GetString();
                if (ma == null || !Guid.TryParse(ma, out id))
                {
                    continue;
                }

                JsonElement diem;
                double s = h.TryGetProperty("_score", out diem) && diem.ValueKind == JsonValueKind.Number ? diem.GetDouble() : 0;
                JsonElement sort;
                JsonArray mang = h.TryGetProperty("sort", out sort)
                    ? (JsonArray)JsonNode.Parse(sort.GetRawText())!
                    : new JsonArray();
                ds.Add(new KetQuaHit { Id = id, Diem = s, Sort = mang });
            }

            return ds;
        }

        private static long Tong(JsonDocument d)
        {
            return d.RootElement.GetProperty("hits").GetProperty("total").GetProperty("value").GetInt64();
        }

        private static TimKiemNhom? Nhom(JsonDocument d)
        {
            JsonElement aggs;
            if (!d.RootElement.TryGetProperty("aggregations", out aggs))
            {
                return null;
            }

            return new TimKiemNhom
            {
                Modality = Dem(aggs, "modality"),
                Domains = Dem(aggs, "domains"),
                Languages = Dem(aggs, "languages"),
                Tools = Dem(aggs, "tool_kinds"),
            };
        }

        private static List<DemNhom> Dem(JsonElement aggs, string ten)
        {
            List<DemNhom> ds = new List<DemNhom>();
            JsonElement a;
            if (!aggs.TryGetProperty(ten, out a))
            {
                return ds;
            }

            foreach (JsonElement b in a.GetProperty("buckets").EnumerateArray())
            {
                ds.Add(new DemNhom { Key = b.GetProperty("key").GetString() ?? string.Empty, Count = b.GetProperty("doc_count").GetInt64() });
            }

            return ds;
        }
    }
}
