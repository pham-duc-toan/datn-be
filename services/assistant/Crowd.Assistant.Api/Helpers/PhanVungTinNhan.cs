using System;
using System.Collections.Generic;
using System.Globalization;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>
    /// Ten va ngay cua phan vung messages theo ngay UTC (messages_pYYYYMMDD) — thuan, khong cham DB, de test.
    /// Chi nhan dung mau "messages_p" + 8 chu so la mot ngay hop le; ten khac (bang la, phan vung dat tay) khong bao gio bi dong toi.
    /// </summary>
    public static class PhanVungTinNhan
    {
        public const string BangCha = "messages";
        public const string TienTo = "messages_p";

        /// <summary>Luon tao san tu hom nay toi hom nay + so ngay nay (ke hoach chatbot 3.4).</summary>
        public const int SoNgayTaoTruoc = 3;

        public static string Ten(DateOnly ngay)
        {
            return TienTo + ngay.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        }

        /// <summary>Doc ngay tu ten phan vung; false neu ten khong dung mau.</summary>
        public static bool TryDocNgay(string? ten, out DateOnly ngay)
        {
            ngay = default;
            if (ten == null || ten.Length != TienTo.Length + 8 || !ten.StartsWith(TienTo, StringComparison.Ordinal))
            {
                return false;
            }

            for (int i = TienTo.Length; i < ten.Length; i++)
            {
                if (ten[i] < '0' || ten[i] > '9')
                {
                    return false;
                }
            }

            return DateOnly.TryParseExact(ten.Substring(TienTo.Length), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out ngay);
        }

        /// <summary>Cac ngay can co phan vung: hom nay → hom nay + SoNgayTaoTruoc.</summary>
        public static IReadOnlyList<DateOnly> NgayCanCo(DateOnly homNay)
        {
            List<DateOnly> ds = new List<DateOnly>();
            for (int i = 0; i <= SoNgayTaoTruoc; i++)
            {
                ds.Add(homNay.AddDays(i));
            }

            return ds;
        }

        /// <summary>Phan vung co ngay NHO HON moc nay bi bo; cuoc tro chuyen co tin cuoi truoc moc nay bi xoa.</summary>
        public static DateOnly MocGiu(DateOnly homNay, int soNgayGiu)
        {
            return homNay.AddDays(-soNgayGiu);
        }

        /// <summary>Moc theo gio: 00:00 UTC cua <see cref="MocGiu"/>.</summary>
        public static DateTimeOffset MocGiuGio(DateOnly homNay, int soNgayGiu)
        {
            return DauNgay(MocGiu(homNay, soNgayGiu));
        }

        public static DateTimeOffset DauNgay(DateOnly ngay)
        {
            return new DateTimeOffset(ngay.Year, ngay.Month, ngay.Day, 0, 0, 0, TimeSpan.Zero);
        }

        public static DateOnly HomNayUtc(DateTimeOffset bayGio)
        {
            DateTime utc = bayGio.UtcDateTime;
            return new DateOnly(utc.Year, utc.Month, utc.Day);
        }
    }
}
