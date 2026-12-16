using System;
using System.Collections.Generic;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Domain.Payouts;

namespace Crowd.Payment.Api.Dtos
{
    public sealed class CreateDepositRequest
    {
        public long AmountVnd { get; init; }

        /// <summary>vnpay | momo | zalopay (bat buoc). Chuyen khoan thu cong di /deposits/manual.</summary>
        public string? Provider { get; init; }
    }

    public sealed class PaymentProvidersResponse
    {
        /// <summary>Cong nap dang mo (co cau hinh + bat trong setting), kem manual_transfer neu bat.</summary>
        public required IReadOnlyList<string> Providers { get; init; }

        /// <summary>Han muc mot lan nap — setting payment.deposit_min_vnd.</summary>
        public long MinVnd { get; init; }

        /// <summary>Han muc mot lan nap — setting payment.deposit_max_vnd.</summary>
        public long MaxVnd { get; init; }
    }

    public sealed class DepositResponse
    {
        public required Guid IntentId { get; init; }

        public required Guid BusinessId { get; init; }

        public required long AmountVnd { get; init; }

        /// <summary>vnpay | momo | zalopay (cong) hoac manual_transfer (chuyen khoan thu cong).</summary>
        public required string Provider { get; init; }

        public required PaymentIntentStatus Status { get; init; }

        /// <summary>Cong thanh toan: mo link nay de tra tien. Chuyen khoan thu cong: null.</summary>
        public string? CheckoutUrl { get; init; }

        /// <summary>Chuyen khoan thu cong: noi dung BAT BUOC ghi khi chuyen khoan.</summary>
        public string? TransferCode { get; init; }

        /// <summary>Chuyen khoan thu cong: thong tin tai khoan nhan (setting payment.manual_transfer_bank_info).</summary>
        public string? BankInfo { get; init; }

        public DateTimeOffset? TransferredAt { get; init; }

        public string? RejectReason { get; init; }

        /// <summary>That bai vi sao: cong_{ma cua cong} | cong_loi (tao lenh loi) | het_han.</summary>
        public string? FailureCode { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? CompletedAt { get; init; }
    }

    public sealed class ApproveDepositRequest
    {
        /// <summary>Ma giao dich tren sao ke ngan hang (tuy chon, khuyen nghi ghi de doi soat).</summary>
        public string? BankTxnRef { get; init; }
    }

    public sealed class RejectDepositRequest
    {
        public string? Reason { get; init; }
    }

    /// <summary>Mot lenh chi tien rut (admin chuyen khoan tay cho nguoi nhan).</summary>
    public sealed class PayoutResponse
    {
        /// <summary>= ma lenh rut ben ledger.</summary>
        public required Guid Id { get; init; }

        public required Guid LabelerId { get; init; }

        /// <summary>
        /// Tai khoan nguoi rut dang bi khoa (admin xem truoc khi chuyen tien). Chi co o danh sach cua admin;
        /// null = khong ro (khong doc duoc du lieu tai khoan luc nay, hoac phan hoi cua thao tac xac nhan).
        /// </summary>
        public bool? AccountLocked { get; init; }

        /// <summary>Ly do khoa (khi AccountLocked = true).</summary>
        public string? AccountLockReason { get; init; }

        /// <summary>So tien phai chuyen (= so tien labeler xin rut).</summary>
        public required long AmountVnd { get; init; }

        public required string BankAccount { get; init; }

        public required PayoutStatus Status { get; init; }

        /// <summary>Ma giao dich ngan hang khi da chuyen.</summary>
        public string? BankTxnRef { get; init; }

        public string? FailureReason { get; init; }

        public Guid? ReviewedBy { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? CompletedAt { get; init; }
    }

    public sealed class MarkPayoutPaidRequest
    {
        /// <summary>Ma giao dich tren sao ke ngan hang cua lan chuyen khoan (bat buoc).</summary>
        public string? BankTxnRef { get; init; }
    }

    public sealed class MarkPayoutFailedRequest
    {
        /// <summary>Ly do khong chuyen duoc — hien cho nguoi nhan.</summary>
        public string? Reason { get; init; }
    }

    public sealed class PagedResponse<T>
    {
        public required IReadOnlyList<T> Items { get; init; }

        public required int Page { get; init; }

        public required int PageSize { get; init; }

        public required int Total { get; init; }

        /// <summary>Con trang sau. Danh sach lich su (khong dem toan bo) dung truong nay; Total khi do chi la so da thay toi trang nay.</summary>
        public bool? HasMore { get; init; }
    }
}
