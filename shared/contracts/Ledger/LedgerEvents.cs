using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Ledger
{
    // Event ledger-svc phat ra NGOAI escrow.reserved / escrow.rejected (xem
    // EscrowEvents.cs). Tien luon la long, so nguyen dong (VD-M-07).

    /// <summary>
    /// Mot khoan thu da VAO SO DU KHA DUNG cua nguoi lam / nguoi chia se link — rut duoc ngay, khong treo (kien truc
    /// 3.52). Kind: projectReward (thuong bai dat), gateClick (doanh thu cong link), referral (hoa hong gioi thieu).
    /// SourceId = id bai lam / luot click (che do chi theo lo: khoa cua (sharer, link) trong lo).
    /// </summary>
    public sealed record FundsEarned : IEventPayload
    {
        public static string EventType
        {
            get { return "funds.earned"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid EarningId { get; init; }

        public required Guid SourceId { get; init; }

        public required string Kind { get; init; }

        public required Guid LabelerId { get; init; }

        public required Guid ProjectId { get; init; }

        public required long AmountVnd { get; init; }

        public required DateTimeOffset EarnedAt { get; init; }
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

    /// <summary>
    /// Lenh rut DA DUYET qua ledger.stuck_payout_after ma chua co ket qua chuyen khoan (C17). ledger-svc phat MOT LAN moi
    /// lenh (danh dau ben tren lenh, quet lai khong phat lan hai). Nguoi nghe: notification (tao MOT thong bao cho vai tro
    /// admin, link toi man Chi tien rut loc dung lenh) — khong con la viec tay "rut_tien_treo".
    /// </summary>
    public sealed record WithdrawalPayoutOverdue : IEventPayload
    {
        public static string EventType
        {
            get { return "withdrawal.payout_overdue"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid WithdrawalId { get; init; }

        /// <summary>Nguoi rut (labeler) — id nguoi nhan tien.</summary>
        public required Guid UserId { get; init; }

        /// <summary>So tien admin phai chuyen.</summary>
        public required long AmountVnd { get; init; }

        /// <summary>Luc lenh duoc duyet (admin duyet hoac he thong tu duyet).</summary>
        public required DateTimeOffset ApprovedAt { get; init; }
    }
}
