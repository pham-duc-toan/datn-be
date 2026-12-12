using System;

namespace Crowd.Ledger.Domain.Accounts
{
    /// <summary>
    /// Ten tai khoan trong so cai (docs 3.3). Moi ten la mot CHUOI co cau truc de
    /// doc bang mat trong psql ma khong phai tra bang khac.
    ///
    /// Khac docs mot cho: ky quy tach THEO DU AN ("escrow:project:{id}") chu
    /// khong gop "business:{id}:escrow". Nho vay:
    ///   - so du cua tai khoan ky quy CHINH LA phan chua dung cua du an do →
    ///     hoan tien khi huy lay dung con so nay (VD-M-10), khong phai tinh lai.
    ///   - chi tra vuot ky quy cua MOT du an bi chan ngay, khong an sang tien
    ///     ky quy cua du an khac cung nguoi thue (VD-M-03).
    /// </summary>
    public static class AccountCodes
    {
        public const string PlatformFee = "platform:fee";

        /// <summary>Tien rut DANG TREN DUONG toi ngan hang: da tru labeler, chua chac chuyen xong.</summary>
        public const string PayoutInFlight = "payout:in_flight";

        public static string BusinessAvailable(Guid businessId)
        {
            return "business:" + businessId + ":available";
        }

        public static string ProjectEscrow(Guid projectId)
        {
            return "escrow:project:" + projectId;
        }

        /// <summary>Vi cua nguoi lam / nguoi chia se link: moi khoan thu vao thang day, rut duoc ngay (kien truc 3.52 — khong treo).</summary>
        public static string LabelerAvailable(Guid labelerId)
        {
            return "labeler:" + labelerId + ":available";
        }

        /// <summary>
        /// Tai khoan doi ung voi the gioi ben ngoai (cong thanh toan). Tien VAO he
        /// thong lam no AM, tien RA lam no duong tro lai — so du am cua no chinh
        /// la tong tien dang nam trong he thong ma cong da thu ho.
        /// </summary>
        public static string Gateway(string provider)
        {
            return "gateway:" + provider;
        }

        /// <summary>Doc id nguoi thue tu ma "business:{id}:available"; ma khac dang do → false.</summary>
        public static bool TryDocNguoiThue(string? code, out Guid businessId)
        {
            businessId = Guid.Empty;
            const string dau = "business:";
            const string duoi = ":available";
            if (code == null || !code.StartsWith(dau, StringComparison.Ordinal) || !code.EndsWith(duoi, StringComparison.Ordinal))
            {
                return false;
            }

            return Guid.TryParse(code.AsSpan(dau.Length, code.Length - dau.Length - duoi.Length), out businessId);
        }

        /// <summary>Doc id du an tu ma "escrow:project:{id}"; ma khac dang do → false.</summary>
        public static bool TryDocKyQuyDuAn(string? code, out Guid projectId)
        {
            projectId = Guid.Empty;
            const string dau = "escrow:project:";
            if (code == null || !code.StartsWith(dau, StringComparison.Ordinal))
            {
                return false;
            }

            return Guid.TryParse(code.AsSpan(dau.Length), out projectId);
        }

        /// <summary>CHI tai khoan cong duoc am. Moi tai khoan khac am la loi tien.</summary>
        public static bool ChoPhepAm(string code)
        {
            return code != null && code.StartsWith("gateway:", StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Mot tai khoan. Balance la BO NHO DEM cua SUM(chuyen vao) − SUM(chuyen ra) trong
    /// bang transfers — nguon su that la bang transfers. Giu cot nay de:
    ///   - kiem "du tien khong" bang MOT cau UPDATE co dieu kien (VD-M-01);
    ///   - doc so du khong phai SUM ca lich su.
    /// Doi soat (ReconciliationService) kiem Balance == vao − ra.
    /// </summary>
    public sealed class Account
    {
        private Account()
        {
            Code = string.Empty;
        }

        public string Code { get; private set; }

        public long Balance { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public static Account Tao(string code, DateTimeOffset luc)
        {
            Account a = new Account();
            a.Code = code;
            a.Balance = 0;
            a.CreatedAt = luc;
            return a;
        }
    }
}
