using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClickHouse.Client.ADO;
using ClickHouse.Client.Copy;
using ClickHouse.Client.Utility;
using Microsoft.Extensions.Options;

namespace Crowd.Admin.Api.Services
{
    /// <summary>Ma 12 chi so — trung ten cot cua admin.thong_ke_ngay va ma chi so cua gRPC StatsSource.</summary>
    public static class ChiSo
    {
        public const string NguoiDungMoi = "new_users";
        public const string DaXacMinh = "identities_verified";
        public const string BiKhoa = "accounts_blocked";
        public const string DuAnPublish = "projects_published";
        public const string DuAnDaCham = "projects_graded";
        public const string DuAnHoanThanh = "projects_completed";
        public const string BaiNop = "attempts_submitted";
        public const string KhieuNai = "appeals_opened";
        public const string TienNap = "deposits_vnd";
        public const string TienRut = "withdrawals_vnd";
        public const string TienTraNguoiLam = "labeler_payouts_vnd";
        public const string GianLan = "fraud_cases_confirmed";

        /// <summary>Thu tu cot trong bang.</summary>
        public static readonly string[] TatCa = new string[]
        {
            NguoiDungMoi, DaXacMinh, BiKhoa, DuAnPublish, DuAnDaCham, DuAnHoanThanh, BaiNop, KhieuNai, TienNap, TienRut,
            TienTraNguoiLam, GianLan,
        };
    }

    /// <summary>Mot dong admin.thong_ke_ngay: so lieu MOT ngay (gio Viet Nam).</summary>
    public sealed class DongThongKeNgay
    {
        public DongThongKeNgay(DateOnly ngay, IReadOnlyDictionary<string, long> giaTri, DateTimeOffset tongHopLuc, string tongHopBoi, Guid lanTongHop)
        {
            if (giaTri == null)
            {
                throw new ArgumentNullException(nameof(giaTri));
            }

            Ngay = ngay;
            GiaTri = giaTri;
            TongHopLuc = tongHopLuc;
            TongHopBoi = tongHopBoi;
            LanTongHop = lanTongHop;
        }

        public DateOnly Ngay { get; }

        /// <summary>Chi so (ma trong ChiSo) → gia tri; thieu = 0.</summary>
        public IReadOnlyDictionary<string, long> GiaTri { get; }

        public DateTimeOffset TongHopLuc { get; }

        public string TongHopBoi { get; }

        public Guid LanTongHop { get; }

        public long Lay(string chiSo)
        {
            long v;
            return GiaTri.TryGetValue(chiSo, out v) ? v : 0;
        }
    }

    /// <summary>
    /// Bang ClickHouse admin.thong_ke_ngay (kien truc 3.57, tao boi ch-init): MOT dong moi ngay da qua, CHI THEM — user
    /// admin_ch chi co SELECT + INSERT. Hiem khi mot ngay bi ghi hai lan (vd lenh INSERT thanh cong nhung mat tra loi roi
    /// ghi lai voi lo khac): doc luon lay dong ghi DAU TIEN cua moi ngay (LIMIT 1 BY ngay) — so lieu da hien khong doi.
    /// </summary>
    public sealed class ThongKeNgayStore
    {
        private static readonly string[] CotGhi = TaoCotGhi();

        private readonly AdminClickHouseOptions _o;

        public ThongKeNgayStore(IOptions<AdminClickHouseOptions> options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _o = options.Value;
        }

        public bool DaCauHinh
        {
            get { return !string.IsNullOrWhiteSpace(_o.ConnectionString); }
        }

        /// <summary>Ngay moi nhat da tong hop; null = bang chua co dong nao.</summary>
        public async Task<DateOnly?> NgayCuoiAsync(CancellationToken ct)
        {
            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    // Khoa sap xep la ngay: max doc tu chi muc phan, khong quet bang.
                    cmd.CommandText = "SELECT maxOrNull(ngay) FROM thong_ke_ngay";
                    object? v = await cmd.ExecuteScalarAsync(ct);
                    if (v == null || v is DBNull)
                    {
                        return null;
                    }

                    return DateOnly.FromDateTime(Convert.ToDateTime(v, CultureInfo.InvariantCulture));
                }
            }
        }

        /// <summary>Ghi cac ngay cua mot lo. Ma chong trung = khoang ngay: ghi lai CUNG lo thi ClickHouse bo qua.</summary>
        public async Task GhiAsync(IReadOnlyList<DongThongKeNgay> lo, CancellationToken ct)
        {
            if (lo == null)
            {
                throw new ArgumentNullException(nameof(lo));
            }

            if (lo.Count == 0)
            {
                return;
            }

            List<object[]> hang = new List<object[]>(lo.Count);
            foreach (DongThongKeNgay d in lo)
            {
                object[] h = new object[CotGhi.Length];
                h[0] = d.Ngay.ToDateTime(TimeOnly.MinValue);
                for (int i = 0; i < ChiSo.TatCa.Length; i++)
                {
                    h[i + 1] = d.Lay(ChiSo.TatCa[i]);
                }

                h[ChiSo.TatCa.Length + 1] = d.TongHopLuc.UtcDateTime;
                h[ChiSo.TatCa.Length + 2] = d.TongHopBoi;
                h[ChiSo.TatCa.Length + 3] = d.LanTongHop;
                hang.Add(h);
            }

            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                c.CustomSettings["insert_deduplication_token"] = "thong-ke-ngay|" + Ngay(lo[0].Ngay) + "|" + Ngay(lo[lo.Count - 1].Ngay);
                await c.OpenAsync(ct);
                using (ClickHouseBulkCopy copy = new ClickHouseBulkCopy(c) { DestinationTableName = "thong_ke_ngay", ColumnNames = CotGhi })
                {
                    await copy.InitAsync();
                    await copy.WriteToServerAsync(hang, ct);
                }
            }
        }

        /// <summary>Cac ngay trong [tu, den] (moi ngay dong ghi dau tien), tang dan.</summary>
        public async Task<List<DongThongKeNgay>> DocAsync(DateOnly tu, DateOnly den, CancellationToken ct)
        {
            string sql = "SELECT ngay, " + string.Join(", ", ChiSo.TatCa) + @", tong_hop_luc, tong_hop_boi, lan_tong_hop
FROM thong_ke_ngay
WHERE ngay >= {tu:Date} AND ngay <= {den:Date}
ORDER BY ngay, tong_hop_luc
LIMIT 1 BY ngay";
            List<DongThongKeNgay> ds = new List<DongThongKeNgay>();
            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.AddParameter("tu", Ngay(tu));
                    cmd.AddParameter("den", Ngay(den));
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            Dictionary<string, long> gt = new Dictionary<string, long>(StringComparer.Ordinal);
                            for (int i = 0; i < ChiSo.TatCa.Length; i++)
                            {
                                gt[ChiSo.TatCa[i]] = Convert.ToInt64(r.GetValue(i + 1), CultureInfo.InvariantCulture);
                            }

                            int k = ChiSo.TatCa.Length + 1;
                            DateOnly ngay = DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(0), CultureInfo.InvariantCulture));
                            DateTime luc = DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(k), CultureInfo.InvariantCulture), DateTimeKind.Utc);
                            Guid lan = Guid.Parse(Convert.ToString(r.GetValue(k + 2), CultureInfo.InvariantCulture) ?? string.Empty);
                            ds.Add(new DongThongKeNgay(ngay, gt, new DateTimeOffset(luc), r.GetString(k + 1), lan));
                        }
                    }
                }
            }

            return ds;
        }

        private static string[] TaoCotGhi()
        {
            List<string> ds = new List<string>();
            ds.Add("ngay");
            ds.AddRange(ChiSo.TatCa);
            ds.Add("tong_hop_luc");
            ds.Add("tong_hop_boi");
            ds.Add("lan_tong_hop");
            return ds.ToArray();
        }

        private static string Ngay(DateOnly d)
        {
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
    }
}
