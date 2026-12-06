using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Payment
{
    /// <summary>
    /// Cong thanh toan XAC NHAN nguoi thue da tra tien (webhook da kiem chu ky).
    /// ledger ghi so: gateway → business:available.
    /// </summary>
    public sealed record DepositConfirmed : IEventPayload
    {
        public static string EventType
        {
            get { return "deposit.confirmed"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        /// <summary>Khoa idempotency cua ledger: mot lan nap ghi so DUNG MOT lan.</summary>
        public required Guid IntentId { get; init; }

        public required Guid BusinessId { get; init; }

        public required long AmountVnd { get; init; }

        /// <summary>"vnpay" | "momo" | "zalopay" | "manual_transfer"</summary>
        public required string Provider { get; init; }

        public required string ProviderTxnId { get; init; }
    }

    /// <summary>
    /// Tien da ROI he thong toi tai khoan ngan hang cua labeler.
    /// v2: them LabelerId, so tien — notification bao cho nguoi rut ma khong can ban sao lenh rut.
    /// v3: NetAmountVnd → AmountVnd (bo khau tru thue, kien truc 3.50).
    /// </summary>
    public sealed record PayoutCompleted : IEventPayload
    {
        public static string EventType
        {
            get { return "payout.completed"; }
        }

        public static int Version
        {
            get { return 3; }
        }

        public required Guid WithdrawalId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }

        /// <summary>"manual_transfer": admin chuyen khoan tu tai khoan cong ty (chua co cong chi ho).</summary>
        public required string Provider { get; init; }

        /// <summary>Ma giao dich ngan hang admin nhap khi xac nhan da chuyen.</summary>
        public required string ProviderTxnId { get; init; }
    }

    /// <summary>
    /// Khong chuyen duoc (admin xac nhan, kem ly do): ledger hoan TOAN BO ve so du kha dung.
    /// v2: them LabelerId, so tien (nhu PayoutCompleted). v3: NetAmountVnd → AmountVnd.
    /// </summary>
    public sealed record PayoutFailed : IEventPayload
    {
        public static string EventType
        {
            get { return "payout.failed"; }
        }

        public static int Version
        {
            get { return 3; }
        }

        public required Guid WithdrawalId { get; init; }

        public required Guid LabelerId { get; init; }

        public required long AmountVnd { get; init; }

        public required string Reason { get; init; }
    }
}
