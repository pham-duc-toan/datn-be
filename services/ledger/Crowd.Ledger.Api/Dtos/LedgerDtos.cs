using System;
using System.Collections.Generic;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;

namespace Crowd.Ledger.Api.Dtos
{
    /// <summary>
    /// Vi cua nguoi dung (FB-04, FL-10). Mot tai khoan co the vua la nguoi thue
    /// vua la labeler nen tra ca hai nhom so.
    /// </summary>
    public sealed class BalanceResponse
    {
        // ---- Nguoi thue ----

        public required long BusinessAvailableVnd { get; init; }

        /// <summary>Tong ky quy dang giu cua cac du an cua ban.</summary>
        public required long EscrowVnd { get; init; }

        // ---- Labeler / nguoi chia se link ----

        /// <summary>Rut duoc ngay — moi khoan thu vao thang day, khong treo (kien truc 3.52).</summary>
        public required long AvailableVnd { get; init; }
    }

    /// <summary>Mot dong lich su giao dich (FB-05, FL-11).</summary>
    public sealed class TransactionResponse
    {
        /// <summary>Id cua lan chuyen (transfers.id) — thu tu ghi so.</summary>
        public required long Seq { get; init; }

        public required TransferType Type { get; init; }

        public required string Reference { get; init; }

        /// <summary>Noi dung cho nguoi dung, kem ten du an neu co (vd: Ky quy du an “Phan loai rac”).</summary>
        public required string Description { get; init; }

        /// <summary>Du an cua dong (dau kia la ket ky quy du an); null voi nap / rut / hoa hong.</summary>
        public Guid? ProjectId { get; init; }

        public string? ProjectName { get; init; }

        /// <summary>Ma tai khoan so cai — danh cho doi ky thuat, giao dien khong hien.</summary>
        public required string AccountCode { get; init; }

        /// <summary>Tai khoan o dau kia cua lan chuyen (tien di toi / den tu dau).</summary>
        public required string CounterpartyAccount { get; init; }

        /// <summary>Duong = tien vao, am = tien ra.</summary>
        public required long AmountVnd { get; init; }

        public required DateTimeOffset At { get; init; }
    }

    public sealed class PagedResponse<T>
    {
        public required IReadOnlyList<T> Items { get; init; }

        public required int Page { get; init; }

        public required int PageSize { get; init; }

        public required int Total { get; init; }
    }

    public sealed class WithdrawRequest
    {
        public long AmountVnd { get; init; }

        public string? BankAccount { get; init; }
    }

    public sealed class WithdrawalResponse
    {
        public required Guid Id { get; init; }

        /// <summary>So tien xin rut = so tien nguoi nhan nhan duoc.</summary>
        public required long AmountVnd { get; init; }

        public required WithdrawalState State { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        /// <summary>Ly do that bai (cong) hoac ly do admin tu choi.</summary>
        public string? FailureReason { get; init; }

        /// <summary>Luc duyet / tu choi (null = con cho duyet).</summary>
        public DateTimeOffset? ReviewedAt { get; init; }
    }

    /// <summary>Lenh rut trong hang doi duyet cua admin.</summary>
    public sealed class AdminWithdrawalResponse
    {
        public required Guid Id { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }

        public required string BankAccount { get; init; }

        public required WithdrawalState State { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        public Guid? ReviewedBy { get; init; }

        public DateTimeOffset? ReviewedAt { get; init; }

        public string? FailureReason { get; init; }
    }

    public sealed class RejectWithdrawalRequest
    {
        public string? Reason { get; init; }
    }

    /// <summary>
    /// Ket qua doi soat so cai (kien truc 3.48) — doc tu ket qua cua job, khong quet so cai.
    /// status: khop | lech (tien sai — su co nghiem trong) | loi (chua doi soat duoc ngay gan nhat) |
    /// chua_doi_soat | khong_ro (kho doi soat chua san sang).
    /// </summary>
    public sealed class ReconciliationResponse
    {
        public required string Status { get; init; }

        /// <summary>false CHI khi so lech that (status = lech).</summary>
        public required bool Healthy { get; init; }

        /// <summary>Ngay (gio Viet Nam) khep gan nhat, yyyy-MM-dd.</summary>
        public required string? LastClosedDay { get; init; }

        /// <summary>Ket qua tung ngay, moi nhat truoc (toi da 30).</summary>
        public required IReadOnlyList<ReconciliationDayResponse> Days { get; init; }

        /// <summary>Lan doi chieu toan bo gan nhat.</summary>
        public required ReconciliationDayResponse? LastFullCheck { get; init; }

        /// <summary>Lan quet tien treo gan nhat.</summary>
        public required ReconciliationDayResponse? Stuck { get; init; }
    }

    public sealed class ReconciliationDayResponse
    {
        public required string Day { get; init; }

        /// <summary>khop | lech | loi.</summary>
        public required string Status { get; init; }

        public required long TransferCount { get; init; }

        public required long AccountCount { get; init; }

        public required long MismatchCount { get; init; }

        /// <summary>Tom tat bang loi thuong cho admin.</summary>
        public required string Summary { get; init; }

        /// <summary>JSON chi tiet cho doi ky thuat (tai khoan lech, mau...).</summary>
        public required string TechnicalDetail { get; init; }

        public required DateTimeOffset CheckedAt { get; init; }
    }
}
