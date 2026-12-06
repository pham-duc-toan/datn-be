using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Ledger
{
    // Event ledger-svc phat ra NGOAI escrow.reserved / escrow.rejected (xem
    // EscrowEvents.cs). Tien luon la long, so nguyen dong (VD-M-07).

    /// <summary>Nhan duoc duyet: tien vao so du CHO cua labeler, treo HoldDays ngay.</summary>
    public sealed record FundsHeld : IEventPayload
    {
        public static string EventType
        {
            get { return "funds.held"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid HoldId { get; init; }

        public required Guid AnnotationId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }

        public required DateTimeOffset ReleaseAt { get; init; }
    }

    /// <summary>Het thoi gian treo: tien chuyen sang so du kha dung, rut duoc.</summary>
    public sealed record HoldExpired : IEventPayload
    {
        public static string EventType
        {
            get { return "hold.expired"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid HoldId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }
    }

    /// <summary>Du an ket thuc binh thuong: phan ky quy con du tra ve nguoi thue.</summary>
    public sealed record EscrowReleased : IEventPayload
    {
        public static string EventType
        {
            get { return "escrow.released"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid OwnerId { get; init; }

        public required long AmountVnd { get; init; }
    }

    /// <summary>Du an bi huy: hoan phan ky quy chua dung (VD-M-10).</summary>
    public sealed record RefundIssued : IEventPayload
    {
        public static string EventType
        {
            get { return "refund.issued"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid OwnerId { get; init; }

        public required long AmountVnd { get; init; }
    }

    /// <summary>
    /// Labeler xin rut: ledger DA tru so du kha dung (tien nam o tai khoan
    /// "dang chuyen"). payment-svc thuc hien chuyen khoan qua cong.
    /// </summary>
    public sealed record PayoutRequested : IEventPayload
    {
        public static string EventType
        {
            get { return "payout.requested"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        /// <summary>Khoa idempotency o payment-svc va o cong thanh toan.</summary>
        public required Guid WithdrawalId { get; init; }

        public required Guid LabelerId { get; init; }

        /// <summary>So tien admin phai chuyen = so tien labeler xin rut (khong khau tru thue — kien truc 3.50).</summary>
        public required long AmountVnd { get; init; }

        public required string BankAccount { get; init; }
    }

    /// <summary>
    /// Admin tu choi lenh rut dang cho duyet — but toan dao, tien ve vi kha dung. Nguoi nghe:
    /// notification (bao labeler kem ly do). Rut thanh cong / that bai thi xem payout.completed / failed.
    /// </summary>
    public sealed record WithdrawalRejected : IEventPayload
    {
        public static string EventType
        {
            get { return "withdrawal.rejected"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid WithdrawalId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }

        public required string Reason { get; init; }
    }

    /// <summary>
    /// Lenh rut vao HANG DOI DUYET cua admin (khong tu duyet: setting ledger.withdraw_auto_approve tat hoac vuot tran).
    /// admin-svc dung de dua vao hang doi duyet chung; ket thuc bang payout.requested (duyet) / withdrawal.rejected.
    /// </summary>
    public sealed record WithdrawalReviewRequested : IEventPayload
    {
        public static string EventType
        {
            get { return "withdrawal.review_requested"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid WithdrawalId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }
    }
}
