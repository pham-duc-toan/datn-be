using System;
using System.Collections.Generic;

namespace Crowd.Ledger.Domain.DoiSoat
{
    /// <summary>
    /// Ngay doi soat (kien truc 3.48): sổ khep theo NGAY GIO VIET NAM (UTC+7, khong co gio mua he) — trung ngay tren
    /// bao cao cua cong thanh toan va ngay ke toan. Ngay D = [D 00:00 +07:00, D+1 00:00 +07:00).
    /// </summary>
    public static class NgayDoiSoat
    {
        public static readonly TimeSpan LechVietNam = TimeSpan.FromHours(7);

        /// <summary>Toi da bay nhieu ngay khep trong mot lan chay (lan dau chay tren he thong cu: lam dan, khong dung lau).</summary>
        public const int SoNgayToiDaMoiLan = 31;

        public static DateOnly CuaThoiDiem(DateTimeOffset luc)
        {
            return DateOnly.FromDateTime(luc.ToOffset(LechVietNam).DateTime);
        }

        public static DateTimeOffset BatDau(DateOnly ngay)
        {
            return new DateTimeOffset(ngay.ToDateTime(TimeOnly.MinValue), LechVietNam).ToUniversalTime();
        }

        public static DateTimeOffset KetThuc(DateOnly ngay)
        {
            return BatDau(ngay.AddDays(1));
        }

        /// <summary>
        /// Cac ngay du dieu kien khep, theo thu tu: tu ngay sau ngay da khep cuoi (hoac ngay co giao dich dau tien neu
        /// chua khep ngay nao) toi ngay ma (cuoi ngay + choSauNuaDem) da qua. Ngay sau phu thuoc so du cuoi ngay truoc,
        /// nen bat buoc lam theo thu tu va dung o ngay dau tien loi.
        /// </summary>
        public static List<DateOnly> CanKhep(DateOnly? daKhepCuoi, DateOnly? ngayDauTien, DateTimeOffset bayGio, TimeSpan choSauNuaDem, int toiDa)
        {
            List<DateOnly> kq = new List<DateOnly>();
            DateOnly? batDau = daKhepCuoi.HasValue ? daKhepCuoi.Value.AddDays(1) : ngayDauTien;
            if (!batDau.HasValue || toiDa <= 0)
            {
                return kq;
            }

            DateOnly d = batDau.Value;
            while (kq.Count < toiDa && KetThuc(d) + choSauNuaDem <= bayGio)
            {
                kq.Add(d);
                d = d.AddDays(1);
            }

            return kq;
        }

        /// <summary>
        /// Chon ngau nhien k ngay cu (truoc ngay khep cuoi) de kiem lai lich su. Seed co dinh theo lan chay de
        /// test lap lai duoc.
        /// </summary>
        public static List<DateOnly> ChonNgayKiemLai(DateOnly ngayDau, DateOnly ngayCuoi, int k, int seed)
        {
            List<DateOnly> kq = new List<DateOnly>();
            int tong = ngayCuoi.DayNumber - ngayDau.DayNumber + 1;
            if (k <= 0 || tong <= 0)
            {
                return kq;
            }

            if (k >= tong)
            {
                for (int i = 0; i < tong; i++)
                {
                    kq.Add(ngayDau.AddDays(i));
                }

                return kq;
            }

            Random r = new Random(seed);
            HashSet<int> da = new HashSet<int>();
            while (da.Count < k)
            {
                da.Add(r.Next(tong));
            }

            List<int> ds = new List<int>(da);
            ds.Sort();
            foreach (int i in ds)
            {
                kq.Add(ngayDau.AddDays(i));
            }

            return kq;
        }
    }
}
