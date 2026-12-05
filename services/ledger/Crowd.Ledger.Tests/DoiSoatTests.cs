using System;
using System.Collections.Generic;
using Crowd.Ledger.Domain.DoiSoat;
using Xunit;

namespace Crowd.Ledger.Tests
{
    /// <summary>Job doi soat (kien truc 3.48): ngay gio Viet Nam, ngay can khep, ngay kiem lai, ma viec co dinh.</summary>
    public sealed class DoiSoatTests
    {
        private static readonly TimeSpan Cho = TimeSpan.FromMinutes(15);

        [Fact]
        public void Ngay_viet_nam_bat_dau_luc_17h_utc_hom_truoc()
        {
            DateOnly d = new DateOnly(2026, 12, 4);
            Assert.Equal(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero), NgayDoiSoat.BatDau(d));
            Assert.Equal(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero), NgayDoiSoat.KetThuc(d));
            Assert.Equal(TimeSpan.Zero, NgayDoiSoat.BatDau(d).Offset);
        }

        [Fact]
        public void Thoi_diem_sau_17h_utc_thuoc_ngay_viet_nam_hom_sau()
        {
            Assert.Equal(new DateOnly(2026, 12, 5), NgayDoiSoat.CuaThoiDiem(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero)));
            Assert.Equal(new DateOnly(2026, 12, 4), NgayDoiSoat.CuaThoiDiem(new DateTimeOffset(2026, 12, 4, 16, 59, 59, TimeSpan.Zero)));
        }

        [Fact]
        public void Chua_qua_gio_cho_sau_nua_dem_thi_chua_khep_hom_qua()
        {
            // 00:10 gio VN ngay 5/12 = 17:10 UTC ngay 4/12: hom qua (4/12) ket thuc luc 00:00, cho 15 phut chua du.
            DateTimeOffset bayGio = new DateTimeOffset(2026, 12, 4, 17, 10, 0, TimeSpan.Zero);
            List<DateOnly> ds = NgayDoiSoat.CanKhep(new DateOnly(2026, 12, 3), null, bayGio, Cho, 31);
            Assert.Empty(ds);

            ds = NgayDoiSoat.CanKhep(new DateOnly(2026, 12, 3), null, bayGio.AddMinutes(5), Cho, 31);
            Assert.Equal(new List<DateOnly> { new DateOnly(2026, 12, 4) }, ds);
        }

        [Fact]
        public void Lan_dau_khep_tu_ngay_co_giao_dich_dau_tien_va_toi_da_n_ngay()
        {
            DateTimeOffset bayGio = new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero);
            List<DateOnly> ds = NgayDoiSoat.CanKhep(null, new DateOnly(2026, 11, 25), bayGio, Cho, 31);
            Assert.Equal(10, ds.Count);
            Assert.Equal(new DateOnly(2026, 11, 25), ds[0]);
            Assert.Equal(new DateOnly(2026, 12, 4), ds[9]);

            Assert.Equal(3, NgayDoiSoat.CanKhep(null, new DateOnly(2026, 11, 25), bayGio, Cho, 3).Count);
            Assert.Empty(NgayDoiSoat.CanKhep(null, null, bayGio, Cho, 31));
        }

        [Fact]
        public void Chon_ngay_kiem_lai_khong_trung_nam_trong_khoang_va_lap_lai_duoc()
        {
            DateOnly dau = new DateOnly(2026, 1, 1);
            DateOnly cuoi = new DateOnly(2026, 12, 31);
            List<DateOnly> a = NgayDoiSoat.ChonNgayKiemLai(dau, cuoi, 5, 42);
            List<DateOnly> b = NgayDoiSoat.ChonNgayKiemLai(dau, cuoi, 5, 42);
            Assert.Equal(a, b);
            Assert.Equal(5, new HashSet<DateOnly>(a).Count);
            Assert.All(a, d => Assert.InRange(d, dau, cuoi));

            Assert.Equal(3, NgayDoiSoat.ChonNgayKiemLai(dau, dau.AddDays(2), 10, 1).Count);
            Assert.Empty(NgayDoiSoat.ChonNgayKiemLai(dau, cuoi, 0, 1));
            Assert.Empty(NgayDoiSoat.ChonNgayKiemLai(cuoi, dau, 3, 1));
        }

        [Fact]
        public void Ma_viec_co_dinh_theo_khoa()
        {
            Guid a = MaCoDinh.Tu("rut_tien_treo:abc");
            Assert.Equal(a, MaCoDinh.Tu("rut_tien_treo:abc"));
            Assert.NotEqual(a, MaCoDinh.Tu("rut_tien_treo:abd"));
            Assert.Equal(5, a.Version);
        }
    }
}
