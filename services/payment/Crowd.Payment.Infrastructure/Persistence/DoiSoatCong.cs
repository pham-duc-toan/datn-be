using System;

namespace Crowd.Payment.Infrastructure.Persistence
{
    /// <summary>
    /// SO CUA CONG GIA LAP (sandbox) — bang nay dong vai he thong cua CONG, khong phai so cua payment-svc: moi khi cong
    /// gia lap THAT SU thu tien (trang thanh toan bam "tra tien") hoac chuyen tien ra (lenh chi khong bi tu choi), no
    /// ghi mot dong o day. Bao cao quyet toan cua cong sandbox doc tu bang nay. Cong that (VNPay, MoMo...) giu so nay
    /// ben ho va gui file / API doi soat.
    /// </summary>
    public sealed class GiaoDichCongGiaLap
    {
        /// <summary>Ma giao dich phia cong (SBX-D-..., SBX-P-...).</summary>
        public string ProviderTxnId { get; set; } = string.Empty;

        /// <summary>"nap" | "chi".</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Ma lenh cua merchant (intent id / payout id) — cong nhan luc tao giao dich.</summary>
        public Guid Reference { get; set; }

        public long AmountVnd { get; set; }

        public DateTimeOffset OccurredAt { get; set; }
    }

    /// <summary>Ket qua doi soat voi cong cua MOT ngay (gio Viet Nam), MOT cong. Provider "*" = dong tong cua ngay.</summary>
    public sealed class DoiSoatCongNgay
    {
        public DateOnly Day { get; set; }

        public string Provider { get; set; } = string.Empty;

        /// <summary>Cong ↔ payment: khop | lech | khong_ho_tro (cong chua co bao cao tu dong).</summary>
        public string GatewayStatus { get; set; } = string.Empty;

        /// <summary>Payment ↔ so cai: khop | lech.</summary>
        public string LedgerStatus { get; set; } = string.Empty;

        public int GatewayCount { get; set; }

        public long GatewayTotalVnd { get; set; }

        public int SystemCount { get; set; }

        public long SystemTotalVnd { get; set; }

        public int LedgerCount { get; set; }

        public long LedgerTotalVnd { get; set; }

        public int MismatchCount { get; set; }

        /// <summary>Tom tat bang loi thuong cho admin.</summary>
        public string Summary { get; set; } = string.Empty;

        /// <summary>JSON chi tiet cho doi ky thuat.</summary>
        public string Detail { get; set; } = "{}";

        public DateTimeOffset CheckedAt { get; set; }
    }
}
