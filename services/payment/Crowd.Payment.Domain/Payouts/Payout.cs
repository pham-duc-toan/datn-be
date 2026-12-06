using System;
using Crowd.Payment.Domain.Common;

namespace Crowd.Payment.Domain.Payouts
{
    public enum PayoutStatus
    {
        /// <summary>Cho admin chuyen khoan cho nguoi nhan.</summary>
        Requested,

        /// <summary>Admin da chuyen khoan xong (co ma giao dich ngan hang).</summary>
        Succeeded,

        /// <summary>Khong chuyen duoc (sai tai khoan, ngan hang tra ve...) — ledger hoan tien vao vi.</summary>
        Failed,
    }

    /// <summary>
    /// Mot lenh chi tien rut cho labeler. Id = WithdrawalId cua ledger.
    ///
    /// CHI TAY: nen tang chua co hop dong chi ho voi cong thanh toan (MoMo / VNPay / ZaloPay o day chi co chieu
    /// NAP), nen admin tu chuyen khoan tu tai khoan cong ty roi xac nhan tren trang quan tri:
    ///   - "Da chuyen" kem ma giao dich ngan hang → Succeeded → payout.completed (ledger ghi tien da roi he thong);
    ///   - "Khong chuyen duoc" kem ly do → Failed → payout.failed (ledger tra lai toan bo vao vi).
    /// Ma giao dich ngan hang UNIQUE: mot lan chuyen khoan khong xac nhan duoc cho HAI lenh.
    /// </summary>
    public sealed class Payout
    {
        /// <summary>Do dai toi da cua ma giao dich ngan hang / ly do.</summary>
        public const int DoDaiMaToiDa = 100;

        public const int DoDaiLyDoToiDa = 500;

        private Payout()
        {
            BankAccount = string.Empty;
        }

        public Guid Id { get; private set; }

        public Guid LabelerId { get; private set; }

        public long AmountVnd { get; private set; }

        public string BankAccount { get; private set; }

        public PayoutStatus Status { get; private set; }

        /// <summary>Ma giao dich tren sao ke ngan hang khi da chuyen.</summary>
        public string? ProviderTxnId { get; private set; }

        /// <summary>Ly do khong chuyen duoc.</summary>
        public string? FailureReason { get; private set; }

        /// <summary>Admin da xac nhan (chuyen xong hoac khong chuyen duoc).</summary>
        public Guid? ReviewedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset? CompletedAt { get; private set; }

        public static Payout Tao(Guid withdrawalId, Guid labelerId, long amountVnd, string bankAccount, DateTimeOffset luc)
        {
            if (amountVnd <= 0)
            {
                throw new InvalidValueException("so_tien_khong_hop_le", "Số tiền chuyển phải lớn hơn 0.");
            }

            Payout p = new Payout();
            p.Id = withdrawalId;
            p.LabelerId = labelerId;
            p.AmountVnd = amountVnd;
            p.BankAccount = bankAccount;
            p.Status = PayoutStatus.Requested;
            p.CreatedAt = luc;
            return p;
        }

        /// <summary>Admin da chuyen khoan cho nguoi nhan. maGiaoDich = ma tren sao ke ngan hang (bat buoc).</summary>
        public void DaChuyen(Guid nguoiXacNhan, string? maGiaoDich, DateTimeOffset luc)
        {
            ChiKhiChoChi();

            string ma = maGiaoDich == null ? string.Empty : maGiaoDich.Trim();
            if (ma.Length == 0 || ma.Length > DoDaiMaToiDa)
            {
                throw new InvalidValueException("thieu_ma_giao_dich", "Nhập mã giao dịch ngân hàng của lần chuyển khoản (1–" + DoDaiMaToiDa + " ký tự).");
            }

            Status = PayoutStatus.Succeeded;
            ProviderTxnId = ma;
            ReviewedBy = nguoiXacNhan;
            CompletedAt = luc;
        }

        /// <summary>Khong chuyen duoc (sai so tai khoan, ngan hang tu choi...). Ly do hien cho nguoi nhan.</summary>
        public void KhongChuyenDuoc(Guid nguoiXacNhan, string? lyDo, DateTimeOffset luc)
        {
            ChiKhiChoChi();

            string ly = lyDo == null ? string.Empty : lyDo.Trim();
            if (ly.Length == 0 || ly.Length > DoDaiLyDoToiDa)
            {
                throw new InvalidValueException("thieu_ly_do", "Ghi lý do không chuyển được (1–" + DoDaiLyDoToiDa + " ký tự).");
            }

            Status = PayoutStatus.Failed;
            FailureReason = ly;
            ReviewedBy = nguoiXacNhan;
            CompletedAt = luc;
        }

        private void ChiKhiChoChi()
        {
            if (Status != PayoutStatus.Requested)
            {
                throw new RuleViolationException("lenh_chi_da_chot", "Lệnh chi đã được xử lý trước đó.");
            }
        }
    }
}
