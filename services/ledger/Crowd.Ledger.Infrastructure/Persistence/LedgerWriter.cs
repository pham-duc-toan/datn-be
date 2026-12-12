using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.ChiTieu;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Infrastructure.Persistence
{
    /// <summary>
    /// CON DUONG DUY NHAT de ghi vao so cai. Khong code nao khac duoc them Transfer hay sua
    /// accounts.balance.
    ///
    /// KHONG co khoa toan cuc: moi lan ghi chi khoa DUNG cac hang accounts no cham vao
    /// (SELECT ... FOR UPDATE). Hai giao dich khong chung tai khoan nao chay song song — vd hai
    /// labeler rut tien, hai nguoi thue ky quy. Giao dich chung tai khoan (cung labeler, hoac
    /// cung platform:fee) xep hang tren hang do.
    ///
    /// Moi lan ghi, TRONG transaction dang mo cua noi goi:
    ///   1. Tao (neu chua co) va KHOA cac tai khoan cua posting, theo THU TU MA tai khoan. Moi
    ///      giao dich khoa cung mot thu tu → hai giao dich khong the cho nhau vong tron (deadlock).
    ///   2. (Type, Reference) da co → khong ghi lai (VD-M-02), tra false. Kiem SAU khi khoa: hai
    ///      giao dich cung su viec cham cung tai khoan, giao dich sau doi giao dich truoc commit
    ///      roi moi kiem, nen thay hang da ghi.
    ///   3. Cap nhat so du bang UPDATE CO DIEU KIEN balance + d >= 0 (tru tai khoan cong):
    ///      0 dong = khong du tien → nem loi, transaction quay lui (VD-M-01).
    ///   4. Cong bang tong hop chi tieu cua nguoi thue (business_spending_daily, C30) — chi khi lan ghi la moi.
    ///   5. Them cac hang transfers va SaveChanges (commit van do noi goi quyet).
    ///
    /// Cac ham Khoa...Async khac khoa HANG nghiep vu (ky quy, lenh rut) — thay cho khoa toan cuc
    /// truoc day o nhung cho "doc trang thai roi quyet dinh".
    /// </summary>
    public sealed class LedgerWriter
    {
        private readonly LedgerDbContext _db;

        public LedgerWriter(LedgerDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        /// <summary>
        /// Tao (so du 0) va khoa cac tai khoan toi het transaction, theo thu tu ma. Goi TRUOC khi doc
        /// so du de quyet dinh (vd du tien ky quy khong) — "doc" va "ghi" khong bi chen ngang.
        ///
        /// Giao dich ghi NHIEU posting (tra thuong ca du an) nen goi ham nay MOT lan voi moi tai
        /// khoan se cham, truoc posting dau tien: khoa het mot luot theo dung thu tu.
        /// </summary>
        public async Task KhoaTaiKhoanAsync(IEnumerable<string> codes, CancellationToken ct)
        {
            if (codes == null)
            {
                throw new ArgumentNullException(nameof(codes));
            }

            BatBuocCoTransaction();

            List<string> ds = codes.Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList();
            if (ds.Count == 0)
            {
                return;
            }

            string[] mang = ds.ToArray();
            await _db.Database.ExecuteSqlRawAsync(
                "INSERT INTO accounts (code, balance, created_at) " +
                "SELECT c, 0, now() FROM unnest({0}::text[]) AS c ORDER BY c COLLATE \"C\" " +
                "ON CONFLICT (code) DO NOTHING",
                new object[] { mang },
                ct);

            // FOR UPDATE nam tren buoc sap xep: hang duoc khoa dung thu tu ORDER BY.
            await _db.Database.SqlQueryRaw<string>(
                    "SELECT code AS \"Value\" FROM accounts WHERE code = ANY({0}) ORDER BY code COLLATE \"C\" FOR UPDATE",
                    new object[] { mang })
                .ToListAsync(ct);
        }

        public async Task<long> SoDuAsync(string code, CancellationToken ct)
        {
            Account? a = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code, ct);
            return a == null ? 0 : a.Balance;
        }

        /// <summary>Ghi mot posting. false = da ghi tu truoc (cung Type + Reference).</summary>
        public async Task<bool> GhiAsync(Posting posting, CancellationToken ct)
        {
            if (posting == null)
            {
                throw new ArgumentNullException(nameof(posting));
            }

            if (posting.Transfers.Count == 0)
            {
                throw new InvalidValueException("posting_rong", "Lần ghi sổ không có lần chuyển tiền nào.");
            }

            SortedDictionary<string, long> thayDoi = posting.ThayDoiSoDu();
            await KhoaTaiKhoanAsync(thayDoi.Keys, ct);

            bool daCo = await _db.Transfers.AnyAsync(t => t.Type == posting.Type && t.Reference == posting.Reference, ct);
            if (daCo)
            {
                return false;
            }

            foreach (KeyValuePair<string, long> d in thayDoi)
            {
                if (d.Value == 0)
                {
                    continue;
                }

                bool choAm = AccountCodes.ChoPhepAm(d.Key);
                int soDong = await _db.Database.ExecuteSqlRawAsync(
                    "UPDATE accounts SET balance = balance + {0} " +
                    " WHERE code = {1} AND ({2} OR balance + {0} >= 0)",
                    new object[] { d.Value, d.Key, choAm },
                    ct);

                if (soDong == 0)
                {
                    throw new RuleViolationException(
                        "khong_du_so_du",
                        "Tài khoản " + d.Key + " không đủ số dư cho giao dịch này.");
                }
            }

            // Bang tong hop chi tieu cua nguoi thue (C30): cong TRONG cung transaction, chi khi lan ghi nay la moi (da co o tren thi
            // da return) — giao dich lap khong cong hai lan.
            await CongChiTieuAsync(posting, ct);

            _db.Transfers.AddRange(posting.Transfers);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        /// <summary>
        /// Cong cac khoan cua lan ghi vao business_spending_daily (nguoi thue, ngay VN, du an) bang mot cau upsert. Lan ghi chi tu
        /// ky quy (thuong, cong link) chi co ma du an → hoi chu ky quy (project_escrows, khoa chinh theo du an). Khong thay ky quy
        /// thi nem loi — khong de bang tong hop lech so cai im lang.
        /// </summary>
        private async Task CongChiTieuAsync(Posting posting, CancellationToken ct)
        {
            PhatSinhChiTieu? ps = PhanTichChiTieu.Tu(posting);
            if (ps == null)
            {
                return;
            }

            Guid? nguoiThue = ps.BusinessId;
            if (nguoiThue == null)
            {
                nguoiThue = await _db.Escrows.AsNoTracking()
                    .Where(e => e.ProjectId == ps.ProjectId)
                    .Select(e => (Guid?)e.OwnerId)
                    .FirstOrDefaultAsync(ct);
            }

            if (nguoiThue == null)
            {
                throw new InvalidOperationException("Không tìm thấy chủ ký quỹ của dự án " + ps.ProjectId + " để cộng thống kê chi tiêu.");
            }

            Guid chu = nguoiThue.Value;
            DateOnly ngay = PhanTichChiTieu.NgayVietNam(posting.CreatedAt);
            await _db.Database.ExecuteSqlAsync($@"
                INSERT INTO business_spending_daily
                    (business_id, day, project_id, deposited_vnd, reserved_vnd, reward_paid_vnd, gate_paid_vnd, platform_fee_vnd, refunded_vnd)
                VALUES
                    ({chu}, {ngay}, {ps.ProjectId}, {ps.DepositedVnd}, {ps.ReservedVnd}, {ps.RewardPaidVnd}, {ps.GatePaidVnd}, {ps.PlatformFeeVnd}, {ps.RefundedVnd})
                ON CONFLICT (business_id, day, project_id) DO UPDATE SET
                    deposited_vnd = business_spending_daily.deposited_vnd + EXCLUDED.deposited_vnd,
                    reserved_vnd = business_spending_daily.reserved_vnd + EXCLUDED.reserved_vnd,
                    reward_paid_vnd = business_spending_daily.reward_paid_vnd + EXCLUDED.reward_paid_vnd,
                    gate_paid_vnd = business_spending_daily.gate_paid_vnd + EXCLUDED.gate_paid_vnd,
                    platform_fee_vnd = business_spending_daily.platform_fee_vnd + EXCLUDED.platform_fee_vnd,
                    refunded_vnd = business_spending_daily.refunded_vnd + EXCLUDED.refunded_vnd", ct);
        }

        // =====================================================================
        // KHOA HANG NGHIEP VU
        // =====================================================================

        /// <summary>
        /// Khoa (va nap, dang duoc theo doi) ky quy DANG HIEU LUC cua du an (State khac Returned — toi da mot dong, chi muc
        /// ux_project_escrows_dang_giu) toi het transaction. Moi viec doc trang thai ky quy roi quyet dinh chi tien (tra
        /// thuong, tra cong link, dong ky quy) xep hang tren hang nay — thay khoa toan cuc. null = du an chua ky quy
        /// (hoac moi lan gui deu da bi rut ve Nhap).
        /// </summary>
        public async Task<ProjectEscrow?> KhoaKyQuyAsync(Guid projectId, CancellationToken ct)
        {
            BatBuocCoTransaction();
            return await _db.Escrows
                .FromSqlRaw("SELECT * FROM project_escrows WHERE project_id = {0} AND state <> 'Returned' FOR UPDATE", projectId)
                .FirstOrDefaultAsync(ct);
        }

        /// <summary>
        /// Khoa dong ky quy cua MOT lan gui duyet cu the (ke ca dong da Returned) — cho project.returned_to_draft va yeu cau
        /// ky quy, hai viec chi xet dung lan do. null = chua co dong nao cho lan nay.
        /// </summary>
        public async Task<ProjectEscrow?> KhoaKyQuyTheoLanAsync(Guid projectId, int submissionRound, CancellationToken ct)
        {
            BatBuocCoTransaction();
            return await _db.Escrows
                .FromSqlRaw(
                    "SELECT * FROM project_escrows WHERE project_id = {0} AND submission_round = {1} FOR UPDATE",
                    projectId, submissionRound)
                .FirstOrDefaultAsync(ct);
        }

        /// <summary>Khoa lenh rut toi het transaction: admin duyet / tu choi va ket qua cong khong chen nhau.</summary>
        public async Task<Withdrawal?> KhoaLenhRutAsync(Guid withdrawalId, CancellationToken ct)
        {
            BatBuocCoTransaction();
            // withdrawals co concurrency token xmin (cot he thong): SELECT * khong tra, phai lay rieng.
            return await _db.Withdrawals
                .FromSqlRaw("SELECT *, xmin FROM withdrawals WHERE id = {0} FOR UPDATE", withdrawalId)
                .FirstOrDefaultAsync(ct);
        }

        private void BatBuocCoTransaction()
        {
            if (_db.Database.CurrentTransaction == null)
            {
                throw new InvalidOperationException("Ghi sổ cái phải nằm trong một transaction.");
            }
        }
    }
}
