using System;

namespace Crowd.Ledger.Domain.DoiSoat
{
    /// <summary>
    /// Yeu cau cua admin "doi chieu toan bo" (bang reconcile_requests, khoa = loai). Luu BEN trong Postgres thay cho co trong
    /// RAM cua ban nhan lenh HTTP: nhieu ban ledger, ban nhan lenh co the khong lay duoc khoa job (ban kia dang chay) — yeu cau
    /// van nam o day cho toi khi MOT ban lay duoc khoa va doi chieu xong (xoa dong), khong mat im lang; pod bi thay cung khong mat.
    /// </summary>
    public sealed class YeuCauDoiSoat
    {
        public const string ToanBo = "toan_bo";
        public const int DoDaiLoaiToiDa = 20;

        private YeuCauDoiSoat()
        {
            Kind = string.Empty;
        }

        public string Kind { get; private set; }

        /// <summary>Lan admin bam gan nhat. Job chi xoa dong khi dong van la ban no da doc (admin bam them luc dang chay thi giu).</summary>
        public DateTimeOffset RequestedAt { get; private set; }

        public static YeuCauDoiSoat Tao(string kind, DateTimeOffset luc)
        {
            if (string.IsNullOrWhiteSpace(kind) || kind.Length > DoDaiLoaiToiDa)
            {
                throw new ArgumentException("Loai yeu cau khong hop le.", nameof(kind));
            }

            YeuCauDoiSoat y = new YeuCauDoiSoat();
            y.Kind = kind;
            y.RequestedAt = luc;
            return y;
        }
    }
}
