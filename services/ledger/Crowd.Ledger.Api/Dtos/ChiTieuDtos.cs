using System;
using System.Collections.Generic;

namespace Crowd.Ledger.Api.Dtos
{
    /// <summary>GET /ledger/me/spending/summary — số tổng trong khoảng ngày (giờ Việt Nam, cả hai đầu).</summary>
    public sealed class ChiTieuTongResponse
    {
        public required DateOnly From { get; init; }

        public required DateOnly To { get; init; }

        /// <summary>Có giá trị khi đang lọc theo một dự án (khi đó "đã nạp" luôn 0 — tiền nạp không thuộc dự án nào).</summary>
        public Guid? ProjectId { get; init; }

        public required long DepositedVnd { get; init; }

        /// <summary>Tổng tiền đã đưa vào ký quỹ (mỗi lần gửi duyệt tính một lần; phần hoàn về ví nằm ở refundedVnd).</summary>
        public required long ReservedVnd { get; init; }

        public required long RewardPaidVnd { get; init; }

        public required long GatePaidVnd { get; init; }

        public required long PlatformFeeVnd { get; init; }

        public required long RefundedVnd { get; init; }
    }

    /// <summary>Một dòng của bảng theo dự án.</summary>
    public sealed class ChiTieuDuAnDto
    {
        public required Guid ProjectId { get; init; }

        /// <summary>Tên dự án (hỏi project-svc); không lấy được thì "Dự án xxxxxxxx".</summary>
        public required string Name { get; init; }

        /// <summary>Lúc ký quỹ lần đang hiệu lực — điểm bắt đầu của "thời gian chạy"; null nếu dự án không còn ký quỹ nào.</summary>
        public DateTimeOffset? RunFrom { get; init; }

        /// <summary>Lúc dự án kết thúc (đóng ký quỹ); null khi dự án còn chạy.</summary>
        public DateTimeOffset? RunTo { get; init; }

        /// <summary>true = dự án còn chạy (ký quỹ chưa đóng).</summary>
        public required bool Running { get; init; }

        public required long ReservedVnd { get; init; }

        public required long RewardPaidVnd { get; init; }

        public required long GatePaidVnd { get; init; }

        public required long PlatformFeeVnd { get; init; }

        public required long RefundedVnd { get; init; }
    }

    /// <summary>Một cột của biểu đồ chi theo tháng.</summary>
    public sealed class ChiTieuThangDto
    {
        /// <summary>Tháng dạng yyyy-MM.</summary>
        public required string Month { get; init; }

        public required long RewardPaidVnd { get; init; }

        public required long GatePaidVnd { get; init; }

        public required long PlatformFeeVnd { get; init; }
    }

    public sealed class ChiTieuThangResponse
    {
        public required DateOnly From { get; init; }

        public required DateOnly To { get; init; }

        /// <summary>Đủ mọi tháng từ tháng của from đến tháng của to (tháng không phát sinh = 0).</summary>
        public required IReadOnlyList<ChiTieuThangDto> Items { get; init; }
    }

    /// <summary>Dữ liệu dựng bản kê xuất file (nút "Xuất hoá đơn").</summary>
    public sealed class BangKeChiTieu
    {
        public required string TenNguoiThue { get; init; }

        public required string EmailNguoiThue { get; init; }

        public required string TenDonViCungCap { get; init; }

        public required string DiaChiDonViCungCap { get; init; }

        public required DateOnly From { get; init; }

        public required DateOnly To { get; init; }

        /// <summary>Tên dự án đang lọc; null = tất cả dự án.</summary>
        public string? TenDuAnLoc { get; init; }

        public required DateOnly NgayXuat { get; init; }

        public required ChiTieuTongResponse Tong { get; init; }

        public required IReadOnlyList<ChiTieuDuAnDto> DuAn { get; init; }

        public required IReadOnlyList<ChiTieuThangDto> Thang { get; init; }
    }
}
