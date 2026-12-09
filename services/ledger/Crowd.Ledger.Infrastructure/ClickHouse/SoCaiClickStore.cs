using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClickHouse.Client.ADO;
using ClickHouse.Client.Copy;
using ClickHouse.Client.Utility;

namespace Crowd.Ledger.Infrastructure.ClickHouse
{
    /// <summary>Tong tien cua mot chi so trong mot ngay (tong quan admin — kien truc 3.56).</summary>
    public sealed class TienTheoNgay
    {
        public string ChiSo { get; set; } = string.Empty;

        public DateOnly Ngay { get; set; }

        public long Tien { get; set; }
    }

    /// <summary>Mot lan chuyen chep sang kho doi soat.</summary>
    public sealed class DongChuyen
    {
        public long Id { get; set; }

        public string Type { get; set; } = string.Empty;

        public string Reference { get; set; } = string.Empty;

        public string FromAccount { get; set; } = string.Empty;

        public string ToAccount { get; set; } = string.Empty;

        public long Amount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Bien dong mot tai khoan trong mot ngay, tinh tu Postgres (de so voi ban sao).</summary>
    public sealed class BienDongTaiKhoan
    {
        public string Account { get; set; } = string.Empty;

        public long Vao { get; set; }

        public long Ra { get; set; }
    }

    public sealed class SoDuTaiKhoan
    {
        public string Account { get; set; } = string.Empty;

        public long SoDu { get; set; }
    }

    /// <summary>Ket qua mot phep so: bao nhieu dong lech + toi da 50 dong mau cho doi ky thuat.</summary>
    public sealed class KetQuaSo
    {
        public long SoLech { get; set; }

        public List<string> Mau { get; set; } = new List<string>();
    }

    /// <summary>Mot dong ket qua doi soat (bang doi_soat).</summary>
    public sealed class DongDoiSoat
    {
        public DateOnly Ngay { get; set; }

        /// <summary>"ngay" | "toan_bo" | "tien_treo".</summary>
        public string Loai { get; set; } = string.Empty;

        /// <summary>"khop" | "lech" | "loi".</summary>
        public string TrangThai { get; set; } = string.Empty;

        public long SoLanChuyen { get; set; }

        public long SoTaiKhoan { get; set; }

        public long SoLech { get; set; }

        /// <summary>Tom tat bang loi thuong cho admin.</summary>
        public string TomTat { get; set; } = string.Empty;

        /// <summary>Chi tiet cho doi ky thuat (JSON).</summary>
        public string ChiTiet { get; set; } = string.Empty;

        public DateTimeOffset LanChay { get; set; }
    }

    /// <summary>
    /// KHO DOI SOAT cua ledger tren ClickHouse (kien truc 3.48), database "ledger" tren ch-gate.
    ///
    ///   transfers     ban sao lich su chuyen tien (chep tu Postgres). ReplacingMergeTree theo (ngay, id): chep lai
    ///                 bao nhieu lan cung khong dem doi — truy van dung FINAL.
    ///   so_du_ngay    so du CUOI NGAY tung tai khoan co bien dong trong ngay = cuoi ngay truoc + vao − ra.
    ///   pg_bien_dong, pg_so_du
    ///                 bang TAM: job day so lieu doc tu Postgres vao day (theo lo, khong giu trong RAM) roi so
    ///                 bang SQL ngay tren ClickHouse — so trieu tai khoan khong lam phong bo nho cua ledger.
    ///   doi_soat      ket qua tung ngay / lan doi chieu toan bo / lan quet tien treo.
    ///
    /// Ledger KHONG phu thuoc kho nay de chuyen tien: ClickHouse chet thi chi job doi soat dung lai.
    /// </summary>
    public sealed class SoCaiClickStore
    {
        private static readonly string[] Bang = new string[]
        {
            @"CREATE TABLE IF NOT EXISTS transfers
(
    id           Int64,
    type         LowCardinality(String),
    reference    String,
    from_account String,
    to_account   String,
    amount       Int64,
    created_at   DateTime64(6, 'UTC'),
    ngay         Date MATERIALIZED toDate(created_at, 'Asia/Ho_Chi_Minh')
)
ENGINE = ReplacingMergeTree
PARTITION BY toYYYYMM(ngay)
ORDER BY (ngay, id)",
            @"CREATE TABLE IF NOT EXISTS so_du_ngay
(
    ngay      Date,
    account   String,
    vao       Int64,
    ra        Int64,
    cuoi_ngay Int64,
    lan_tinh  DateTime64(3, 'UTC')
)
ENGINE = ReplacingMergeTree(lan_tinh)
PARTITION BY toYYYYMM(ngay)
ORDER BY (account, ngay)",
            @"CREATE TABLE IF NOT EXISTS pg_bien_dong
(
    lan     UUID,
    lan_luc DateTime DEFAULT now(),
    account String,
    vao     Int64,
    ra      Int64
)
ENGINE = MergeTree
ORDER BY (lan, account)
TTL lan_luc + INTERVAL 3 DAY",
            @"CREATE TABLE IF NOT EXISTS pg_so_du
(
    lan     UUID,
    lan_luc DateTime DEFAULT now(),
    account String,
    so_du   Int64
)
ENGINE = MergeTree
ORDER BY (lan, account)
TTL lan_luc + INTERVAL 3 DAY",
            @"CREATE TABLE IF NOT EXISTS doi_soat
(
    ngay         Date,
    loai         LowCardinality(String),
    trang_thai   LowCardinality(String),
    so_lan_chuyen Int64,
    so_tai_khoan Int64,
    so_lech      Int64,
    tom_tat      String,
    chi_tiet     String,
    lan_chay     DateTime64(3, 'UTC')
)
ENGINE = ReplacingMergeTree(lan_chay)
ORDER BY (loai, ngay)",
        };

        private static readonly string[] CotChuyen = new string[] { "id", "type", "reference", "from_account", "to_account", "amount", "created_at" };

        private static readonly string[] CotBienDong = new string[] { "lan", "account", "vao", "ra" };

        private static readonly string[] CotSoDu = new string[] { "lan", "account", "so_du" };

        private static readonly string[] CotKetQua = new string[]
        {
            "ngay", "loai", "trang_thai", "so_lan_chuyen", "so_tai_khoan", "so_lech", "tom_tat", "chi_tiet", "lan_chay",
        };

        // Bien dong theo tai khoan cua MOT ngay, tinh tu ban sao.
        private const string BienDongNgay = @"
SELECT account, sum(v) AS c_vao, sum(r) AS c_ra FROM (
    SELECT to_account AS account, amount AS v, toInt64(0) AS r FROM transfers FINAL WHERE ngay = {d:Date}
    UNION ALL
    SELECT from_account AS account, toInt64(0) AS v, amount AS r FROM transfers FINAL WHERE ngay = {d:Date}
) GROUP BY account";

        private readonly string _chuoiKetNoi;

        public SoCaiClickStore(string chuoiKetNoi)
        {
            if (string.IsNullOrWhiteSpace(chuoiKetNoi))
            {
                throw new ArgumentException("Thieu chuoi ket noi ClickHouse cua ledger (Ledger:ClickHouse).", nameof(chuoiKetNoi));
            }

            _chuoiKetNoi = chuoiKetNoi;
        }

        public async Task TaoBangAsync(CancellationToken ct)
        {
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                foreach (string sql in Bang)
                {
                    await c.ExecuteStatementAsync(sql);
                }
            }
        }

        // =====================================================================
        // Chep
        // =====================================================================

        /// <summary>Thoi diem lan chuyen moi nhat da co trong kho (null = kho rong).</summary>
        public async Task<DateTimeOffset?> MocChepAsync(CancellationToken ct)
        {
            object? v = await GiaTriAsync("SELECT max(created_at) FROM transfers", null, ct);
            if (v == null || v is DBNull)
            {
                return null;
            }

            DateTime t = DateTime.SpecifyKind(Convert.ToDateTime(v, CultureInfo.InvariantCulture), DateTimeKind.Utc);
            if (t.Year < 2000)
            {
                return null;
            }

            return new DateTimeOffset(t);
        }

        public async Task GhiChuyenAsync(IReadOnlyList<DongChuyen> dong, CancellationToken ct)
        {
            if (dong == null || dong.Count == 0)
            {
                return;
            }

            List<object?[]> hang = new List<object?[]>(dong.Count);
            foreach (DongChuyen d in dong)
            {
                hang.Add(new object?[] { d.Id, d.Type, d.Reference, d.FromAccount, d.ToAccount, d.Amount, d.CreatedAt.UtcDateTime });
            }

            await GhiLoAsync("transfers", CotChuyen, hang, ct);
        }

        // =====================================================================
        // Khep ngay
        // =====================================================================

        public async Task GhiPgBienDongAsync(Guid lan, IReadOnlyList<BienDongTaiKhoan> dong, CancellationToken ct)
        {
            if (dong == null || dong.Count == 0)
            {
                return;
            }

            List<object?[]> hang = new List<object?[]>(dong.Count);
            foreach (BienDongTaiKhoan d in dong)
            {
                hang.Add(new object?[] { lan, d.Account, d.Vao, d.Ra });
            }

            await GhiLoAsync("pg_bien_dong", CotBienDong, hang, ct);
        }

        public async Task GhiPgSoDuAsync(Guid lan, IReadOnlyList<SoDuTaiKhoan> dong, CancellationToken ct)
        {
            if (dong == null || dong.Count == 0)
            {
                return;
            }

            List<object?[]> hang = new List<object?[]>(dong.Count);
            foreach (SoDuTaiKhoan d in dong)
            {
                hang.Add(new object?[] { lan, d.Account, d.SoDu });
            }

            await GhiLoAsync("pg_so_du", CotSoDu, hang, ct);
        }

        /// <summary>So bien dong tung tai khoan trong ngay: Postgres (bang tam, lan nay) voi ban sao.</summary>
        public Task<KetQuaSo> SoBienDongNgayAsync(Guid lan, DateOnly ngay, CancellationToken ct)
        {
            string sql = @"
SELECT count(), groupArray(50)(concat(account, ': so cai vao ', toString(p_vao), ' ra ', toString(p_ra),
                                      ' | ban sao vao ', toString(c_vao), ' ra ', toString(c_ra)))
FROM (
    SELECT account, p_vao, p_ra, c_vao, c_ra
    FROM (SELECT account, vao AS p_vao, ra AS p_ra FROM pg_bien_dong WHERE lan = {lan:UUID}) AS p
    FULL OUTER JOIN (" + BienDongNgay + @") AS c USING (account)
    WHERE p_vao != c_vao OR p_ra != c_ra
    ORDER BY account
)";
            return SoAsync(sql, ThamSo(lan, ngay, null), ct);
        }

        /// <summary>
        /// Tong tien theo ngay cho trang tong quan admin (kien truc 3.56, gRPC StatsSource): doc BAN SAO (ngay theo gio Viet
        /// Nam, khoa sap xep (ngay, id) → chi doc cac partition / khoang ngay can) — khong cham Postgres cua so cai.
        ///   deposits_vnd          Deposit (cong → nguoi thue)
        ///   labeler_payouts_vnd   RewardPayout + GateClickPayout + ReferralCommission, CHI phan vao vi nguoi lam
        ///                         (to_account "labeler:..."), khong tinh phi nen tang
        ///   withdrawals_vnd       WithdrawalRequest (nguoi lam xin rut)
        /// Ban sao tre toi da mot chu ky chep (ChepSoCaiWorker).
        /// </summary>
        public async Task<List<TienTheoNgay>> TienTheoNgayAsync(DateOnly tu, DateOnly den, CancellationToken ct)
        {
            const string sql = @"SELECT multiIf(type = 'Deposit', 'deposits_vnd', type = 'WithdrawalRequest', 'withdrawals_vnd', 'labeler_payouts_vnd') AS m,
       ngay, sum(amount) AS tien
FROM transfers FINAL
WHERE ngay >= {tu:Date} AND ngay <= {den:Date}
  AND (type IN ('Deposit', 'WithdrawalRequest')
       OR (type IN ('RewardPayout', 'GateClickPayout', 'ReferralCommission') AND startsWith(to_account, 'labeler:')))
GROUP BY m, ngay";
            Dictionary<string, object> p = new Dictionary<string, object>();
            p.Add("tu", NgaySql(tu));
            p.Add("den", NgaySql(den));
            List<TienTheoNgay> kq = new List<TienTheoNgay>();
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, p);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            TienTheoNgay d = new TienTheoNgay();
                            d.ChiSo = r.GetString(0);
                            d.Ngay = DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(1), CultureInfo.InvariantCulture));
                            d.Tien = Convert.ToInt64(r.GetValue(2), CultureInfo.InvariantCulture);
                            kq.Add(d);
                        }
                    }
                }
            }

            return kq;
        }

        /// <summary>So dong va tong tien cua ngay trong ban sao (de ghi vao ket qua).</summary>
        public async Task<long> SoLanChuyenNgayAsync(DateOnly ngay, CancellationToken ct)
        {
            object? v = await GiaTriAsync("SELECT count() FROM transfers FINAL WHERE ngay = {d:Date}", ThamSo(null, ngay, null), ct);
            return v == null ? 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture);
        }

        /// <summary>Dung so du cuoi ngay cho moi tai khoan co bien dong trong ngay (ngay truoc phai dung xong truoc).</summary>
        public async Task<long> DungSoDuNgayAsync(DateOnly ngay, CancellationToken ct)
        {
            string sql = @"
INSERT INTO so_du_ngay (ngay, account, vao, ra, cuoi_ngay, lan_tinh)
SELECT {d:Date}, bd.account, bd.c_vao, bd.c_ra, tr.cuoi + bd.c_vao - bd.c_ra, now64(3)
FROM (" + BienDongNgay + @") AS bd
LEFT JOIN (
    SELECT account, argMax(cuoi_ngay, ngay) AS cuoi
    FROM so_du_ngay FINAL
    WHERE ngay < {d:Date}
      AND account IN (SELECT to_account FROM transfers WHERE ngay = {d:Date}
                      UNION ALL SELECT from_account FROM transfers WHERE ngay = {d:Date})
    GROUP BY account
) AS tr ON tr.account = bd.account";
            await LenhAsync(sql, ThamSo(null, ngay, null), ct);
            object? v = await GiaTriAsync("SELECT count() FROM so_du_ngay FINAL WHERE ngay = {d:Date}", ThamSo(null, ngay, null), ct);
            return v == null ? 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Doc lan luot (theo ma, tung lo) cac tai khoan co bien dong trong [tu, den] — job lay so du Postgres cua
        /// dung cac tai khoan nay. Doc theo luong, khong nap het vao RAM.
        /// </summary>
        public async Task DocTaiKhoanHoatDongAsync(DateOnly tu, DateOnly den, int lo, Func<List<string>, Task> moiLo, CancellationToken ct)
        {
            if (moiLo == null)
            {
                throw new ArgumentNullException(nameof(moiLo));
            }

            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "SELECT DISTINCT account FROM so_du_ngay WHERE ngay BETWEEN {tu:Date} AND {den:Date} ORDER BY account";
                    cmd.AddParameter("tu", NgaySql(tu));
                    cmd.AddParameter("den", NgaySql(den));
                    List<string> hienTai = new List<string>(lo);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            hienTai.Add(r.GetString(0));
                            if (hienTai.Count >= lo)
                            {
                                await moiLo(hienTai);
                                hienTai = new List<string>(lo);
                            }
                        }
                    }

                    if (hienTai.Count > 0)
                    {
                        await moiLo(hienTai);
                    }
                }
            }
        }

        /// <summary>
        /// So so du Postgres (bang tam, lan nay — tinh tai CUOI ngay den) voi so du theo lich su cua ban sao. tu = null:
        /// doi chieu TOAN BO tai khoan; co tu: chi tai khoan co bien dong trong [tu, den].
        /// </summary>
        public Task<KetQuaSo> SoSoDuAsync(Guid lan, DateOnly? tu, DateOnly den, CancellationToken ct)
        {
            string sql = @"
SELECT count(), groupArray(50)(concat(account, ': so du ', toString(so_du), ' | theo lich su ', toString(cuoi)))
FROM (
    SELECT account, so_du, cuoi
    FROM (SELECT account, so_du FROM pg_so_du WHERE lan = {lan:UUID}) AS p
    FULL OUTER JOIN (" + CuoiNgay(tu.HasValue) + @") AS c USING (account)
    WHERE so_du != cuoi
    ORDER BY account
)";
            return SoAsync(sql, ThamSo(lan, den, tu), ct);
        }

        /// <summary>Tai khoan am (tru tai khoan cong) tai cuoi ngay den, trong so tai khoan co bien dong tu [tu, den].</summary>
        public Task<KetQuaSo> TaiKhoanAmAsync(DateOnly? tu, DateOnly den, CancellationToken ct)
        {
            string sql = @"
SELECT count(), groupArray(50)(concat(account, ' = ', toString(cuoi)))
FROM (" + CuoiNgay(tu.HasValue) + @")
WHERE cuoi < 0 AND NOT startsWith(account, 'gateway:')";
            return SoAsync(sql, ThamSo(null, den, tu), ct);
        }

        /// <summary>Kiem lai mot ngay cu: Postgres (bang tam) voi ban sao — khac nhau nghia la lich su ngay do da bi doi.</summary>
        public Task<KetQuaSo> KiemLaiNgayAsync(Guid lan, DateOnly ngay, CancellationToken ct)
        {
            return SoBienDongNgayAsync(lan, ngay, ct);
        }

        // =====================================================================
        // Ket qua
        // =====================================================================

        public async Task GhiKetQuaAsync(DongDoiSoat k, CancellationToken ct)
        {
            if (k == null)
            {
                throw new ArgumentNullException(nameof(k));
            }

            List<object?[]> hang = new List<object?[]>
            {
                new object?[]
                {
                    k.Ngay.ToDateTime(TimeOnly.MinValue), k.Loai, k.TrangThai, k.SoLanChuyen, k.SoTaiKhoan, k.SoLech,
                    k.TomTat, k.ChiTiet, k.LanChay.UtcDateTime,
                },
            };
            await GhiLoAsync("doi_soat", CotKetQua, hang, ct);
        }

        /// <summary>Ngay khep cuoi cung (khong tinh ngay loi — ngay loi se lam lai).</summary>
        public async Task<DateOnly?> NgayKhepCuoiAsync(CancellationToken ct)
        {
            object? v = await GiaTriAsync(
                "SELECT maxOrNull(ngay) FROM doi_soat FINAL WHERE loai = 'ngay' AND trang_thai != 'loi'", null, ct);
            if (v == null || v is DBNull)
            {
                return null;
            }

            return DateOnly.FromDateTime(Convert.ToDateTime(v, CultureInfo.InvariantCulture));
        }

        public async Task<DongDoiSoat?> KetQuaAsync(string loai, DateOnly ngay, CancellationToken ct)
        {
            List<DongDoiSoat> ds = await DocKetQuaAsync(
                "SELECT ngay, loai, trang_thai, so_lan_chuyen, so_tai_khoan, so_lech, tom_tat, chi_tiet, lan_chay FROM doi_soat FINAL "
                + "WHERE loai = {loai:String} AND ngay = {d:Date}",
                new Dictionary<string, object> { { "loai", loai }, { "d", NgaySql(ngay) } }, ct);
            return ds.Count == 0 ? null : ds[0];
        }

        /// <summary>Ket qua moi nhat truoc: n dong cua mot loai.</summary>
        public Task<List<DongDoiSoat>> GanNhatAsync(string loai, int n, CancellationToken ct)
        {
            return DocKetQuaAsync(
                "SELECT ngay, loai, trang_thai, so_lan_chuyen, so_tai_khoan, so_lech, tom_tat, chi_tiet, lan_chay FROM doi_soat FINAL "
                + "WHERE loai = {loai:String} ORDER BY ngay DESC, lan_chay DESC LIMIT {n:UInt32}",
                new Dictionary<string, object> { { "loai", loai }, { "n", (uint)n } }, ct);
        }

        // =====================================================================
        // Noi bo
        // =====================================================================

        /// <summary>So du cuoi ngay {d} cua tung tai khoan (gia tri cua ngay gan nhat ≤ d); coTu: chi tai khoan co bien dong tu {tu}.</summary>
        private static string CuoiNgay(bool coTu)
        {
            return @"
    SELECT account, argMax(cuoi_ngay, ngay) AS cuoi
    FROM so_du_ngay FINAL
    WHERE ngay <= {d:Date}" + (coTu
                ? " AND account IN (SELECT account FROM so_du_ngay WHERE ngay BETWEEN {tu:Date} AND {d:Date})"
                : string.Empty) + @"
    GROUP BY account";
        }

        private static Dictionary<string, object> ThamSo(Guid? lan, DateOnly ngay, DateOnly? tu)
        {
            Dictionary<string, object> p = new Dictionary<string, object> { { "d", NgaySql(ngay) } };
            if (lan.HasValue)
            {
                p.Add("lan", lan.Value);
            }

            if (tu.HasValue)
            {
                p.Add("tu", NgaySql(tu.Value));
            }

            return p;
        }

        private static string NgaySql(DateOnly d)
        {
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private async Task GhiLoAsync(string bang, string[] cot, List<object?[]> hang, CancellationToken ct)
        {
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseBulkCopy copy = new ClickHouseBulkCopy(c) { DestinationTableName = bang, ColumnNames = cot })
                {
                    await copy.InitAsync();
                    await copy.WriteToServerAsync(hang, ct);
                }
            }
        }

        private async Task LenhAsync(string sql, Dictionary<string, object>? thamSo, CancellationToken ct)
        {
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
            }
        }

        private async Task<object?> GiaTriAsync(string sql, Dictionary<string, object>? thamSo, CancellationToken ct)
        {
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    return await cmd.ExecuteScalarAsync(ct);
                }
            }
        }

        private async Task<KetQuaSo> SoAsync(string sql, Dictionary<string, object> thamSo, CancellationToken ct)
        {
            KetQuaSo kq = new KetQuaSo();
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        if (await r.ReadAsync(ct))
                        {
                            kq.SoLech = Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture);
                            if (r.GetValue(1) is string[] mau)
                            {
                                kq.Mau.AddRange(mau);
                            }
                        }
                    }
                }
            }

            return kq;
        }

        private async Task<List<DongDoiSoat>> DocKetQuaAsync(string sql, Dictionary<string, object> thamSo, CancellationToken ct)
        {
            List<DongDoiSoat> kq = new List<DongDoiSoat>();
            using (ClickHouseConnection c = new ClickHouseConnection(_chuoiKetNoi))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            kq.Add(new DongDoiSoat
                            {
                                Ngay = DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(0), CultureInfo.InvariantCulture)),
                                Loai = r.GetString(1),
                                TrangThai = r.GetString(2),
                                SoLanChuyen = Convert.ToInt64(r.GetValue(3), CultureInfo.InvariantCulture),
                                SoTaiKhoan = Convert.ToInt64(r.GetValue(4), CultureInfo.InvariantCulture),
                                SoLech = Convert.ToInt64(r.GetValue(5), CultureInfo.InvariantCulture),
                                TomTat = r.GetString(6),
                                ChiTiet = r.GetString(7),
                                LanChay = new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(8), CultureInfo.InvariantCulture), DateTimeKind.Utc)),
                            });
                        }
                    }
                }
            }

            return kq;
        }

        private static void GanThamSo(ClickHouseCommand cmd, Dictionary<string, object>? thamSo)
        {
            if (thamSo == null)
            {
                return;
            }

            foreach (KeyValuePair<string, object> p in thamSo)
            {
                cmd.AddParameter(p.Key, p.Value);
            }
        }
    }
}
