using System;

namespace Crowd.Payment.Infrastructure.Persistence
{
    /// <summary>
    /// Ket qua doi soat payment ↔ so cai cua MOT ngay (gio Viet Nam), MOT kenh tien (vnpay, momo, zalopay,
    /// manual_transfer). Provider "*" = dong tong cua ngay, cung la dau "ngay nay da doi soat".
    /// </summary>
    public sealed class DoiSoatCongNgay
    {
        public DateOnly Day { get; set; }

        public string Provider { get; set; } = string.Empty;

        /// <summary>Payment ↔ so cai: khop | lech.</summary>
        public string LedgerStatus { get; set; } = string.Empty;

        /// <summary>So lenh nap / lenh chi thanh cong cua payment trong ngay.</summary>
        public int SystemCount { get; set; }

        public long SystemTotalVnd { get; set; }

        /// <summary>So lan chuyen qua tai khoan cong (gateway:*) cua so cai trong ngay.</summary>
        public int LedgerCount { get; set; }

        public long LedgerTotalVnd { get; set; }

        public int MismatchCount { get; set; }

        /// <summary>Tom tat bang loi thuong cho admin.</summary>
        public string Summary { get; set; } = string.Empty;

        /// <summary>JSON chi tiet cho doi ky thuat.</summary>
        public string Detail { get; set; } = "{}";

        public DateTimeOffset CheckedAt { get; set; }
    }

    /// <summary>
    /// Yeu cau cua admin "doi soat lai ngay X" (bang gateway_reconcile_requests, khoa = ngay). Luu BEN trong Postgres thay cho
    /// danh sach trong RAM cua ban nhan lenh HTTP: nhieu ban payment, ban nhan lenh co the khong lay duoc khoa job (ban kia dang
    /// doi soat) hoac bi thay giua chung — yeu cau van cho o day toi khi MOT ban lay duoc khoa va doi soat xong ngay do (kiem-nhieu-ban
    /// 5.11).
    /// </summary>
    public sealed class YeuCauDoiSoatCong
    {
        public DateOnly Day { get; set; }

        /// <summary>Lan admin bam gan nhat. Job chi xoa dong khi dong van la ban no da doc (bam them luc dang chay thi giu).</summary>
        public DateTimeOffset RequestedAt { get; set; }
    }
}
