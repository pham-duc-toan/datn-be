using System;
using System.Globalization;
using Grpc.Core;

namespace Crowd.BuildingBlocks.Auth.Internal
{
    /// <summary>
    /// Khoang ngay cua RPC StatsSource.GetDailyStats (contracts/grpc/stats/v1/stats_source.proto, kien truc 3.56):
    /// ngay theo gio Viet Nam → moc UTC [TuUtc, DenUtc) de dem tren cot thoi gian co index.
    /// </summary>
    public sealed class KhoangThongKe
    {
        public KhoangThongKe(DateOnly tu, DateOnly den)
        {
            Tu = tu;
            Den = den;
            TuUtc = new DateTimeOffset(tu.ToDateTime(TimeOnly.MinValue), ThongKeNoiBo.LechVietNam).ToUniversalTime();
            DenUtc = new DateTimeOffset(den.AddDays(1).ToDateTime(TimeOnly.MinValue), ThongKeNoiBo.LechVietNam).ToUniversalTime();
        }

        public DateOnly Tu { get; }

        public DateOnly Den { get; }

        /// <summary>00:00 gio Viet Nam cua ngay dau (UTC).</summary>
        public DateTimeOffset TuUtc { get; }

        /// <summary>00:00 gio Viet Nam cua ngay SAU ngay cuoi (UTC) — moc mo.</summary>
        public DateTimeOffset DenUtc { get; }
    }

    /// <summary>Ham dung chung cho cac service phuc vu StatsSource. Ham thuan — test duoc.</summary>
    public static class ThongKeNoiBo
    {
        public const int SoNgayToiDa = 366;

        /// <summary>Viet Nam khong co gio mua he: lech co dinh +7.</summary>
        public static readonly TimeSpan LechVietNam = TimeSpan.FromHours(7);

        /// <summary>Ten mui gio cho SQL (Postgres AT TIME ZONE, ClickHouse toDate).</summary>
        public const string MuiGio = "Asia/Ho_Chi_Minh";

        /// <summary>Doc "yyyy-MM-dd" hai dau; sai dinh dang / nguoc / qua 366 ngay → RpcException InvalidArgument.</summary>
        public static KhoangThongKe DocKhoang(string? tu, string? den)
        {
            DateOnly a;
            DateOnly b;
            if (!DateOnly.TryParseExact(tu ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out a)
                || !DateOnly.TryParseExact(den ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out b))
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "from_date / to_date phai dang yyyy-MM-dd."));
            }

            if (a > b || b.DayNumber - a.DayNumber + 1 > SoNgayToiDa)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "from_date <= to_date, toi da " + SoNgayToiDa + " ngay."));
            }

            return new KhoangThongKe(a, b);
        }

        public static string Ngay(DateOnly d)
        {
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Ngay theo gio Viet Nam cua mot thoi diem.</summary>
        public static DateOnly NgayVietNam(DateTimeOffset luc)
        {
            return DateOnly.FromDateTime(luc.ToOffset(LechVietNam).DateTime);
        }

        /// <summary>Hom qua theo gio Viet Nam — ngay moi nhat duoc tong hop (hom nay chua het ngay).</summary>
        public static DateOnly HomQua(DateTimeOffset bayGio)
        {
            return NgayVietNam(bayGio).AddDays(-1);
        }

        /// <summary>
        /// Chi tra so CHOT: ngay cuoi cua khoang sau chotToi (hom nay chua het ngay; ledger: ngay chua khep doi soat)
        /// → RpcException FailedPrecondition, admin thu lai sau.
        /// </summary>
        public static void KiemDaChot(KhoangThongKe k, DateOnly chotToi)
        {
            if (k == null)
            {
                throw new ArgumentNullException(nameof(k));
            }

            if (k.Den > chotToi)
            {
                throw new RpcException(new Status(StatusCode.FailedPrecondition,
                    "So lieu chi chot toi het ngay " + Ngay(chotToi) + "; to_date = " + Ngay(k.Den) + "."));
            }
        }

        /// <summary>Ngay dang "yyyy-MM-dd" cho truong first_date cua GetCoverage (null = chua co du lieu → rong).</summary>
        public static string NgayHoacRong(DateOnly? d)
        {
            return d.HasValue ? Ngay(d.Value) : string.Empty;
        }

        /// <summary>timestamptz doc tu Postgres (DateTime UTC) → ngay gio Viet Nam; null (bang rong) → null.</summary>
        public static DateOnly? NgayCuaThoiDiem(DateTime? utc)
        {
            if (!utc.HasValue)
            {
                return null;
            }

            return NgayVietNam(new DateTimeOffset(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc)));
        }

        public static string Ngay(DateTime d)
        {
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Mot dong (ngay, so) doc tu SQL dem theo ngay.</summary>
    public sealed class DemTheoNgay
    {
        public DateTime Ngay { get; set; }

        public long So { get; set; }
    }
}
