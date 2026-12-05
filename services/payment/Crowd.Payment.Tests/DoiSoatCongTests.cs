using System;
using System.Collections.Generic;
using Crowd.Payment.Domain.DoiSoat;
using Xunit;

namespace Crowd.Payment.Tests
{
    /// <summary>Doi soat voi cong (kien truc 3.48): so hai ben theo ma lenh, giai thich giao dich sat nua dem.</summary>
    public sealed class DoiSoatCongTests
    {
        private static readonly Guid A = Guid.NewGuid();
        private static readonly Guid B = Guid.NewGuid();
        private static readonly Guid C = Guid.NewGuid();

        private static GiaoDichDoiChieu Nap(Guid ma, long tien)
        {
            return new GiaoDichDoiChieu(ChieuTien.Nap, ma, tien, null);
        }

        private static GiaoDichDoiChieu Chi(Guid ma, long tien)
        {
            return new GiaoDichDoiChieu(ChieuTien.Chi, ma, tien, null);
        }

        [Fact]
        public void Hai_ben_giong_nhau_la_khop()
        {
            KetQuaHaiBen kq = DoiChieuCong.So(
                new List<GiaoDichDoiChieu> { Nap(A, 100), Chi(B, 50) },
                new List<GiaoDichDoiChieu> { Chi(B, 50), Nap(A, 100) });
            Assert.True(kq.Khop);
            Assert.Equal(2, kq.SoKhop);
        }

        [Fact]
        public void Chi_mot_ben_va_lech_tien_tach_rieng()
        {
            KetQuaHaiBen kq = DoiChieuCong.So(
                new List<GiaoDichDoiChieu> { Nap(A, 100), Nap(B, 70) },
                new List<GiaoDichDoiChieu> { Nap(A, 90), Nap(C, 10) });
            Assert.False(kq.Khop);
            Assert.Single(kq.ChiBenTrai);
            Assert.Equal(B, kq.ChiBenTrai[0].Ma);
            Assert.Single(kq.ChiBenPhai);
            Assert.Equal(C, kq.ChiBenPhai[0].Ma);
            Assert.Single(kq.LechTien);
            Assert.Equal(100, kq.LechTien[0].Key.SoTien);
            Assert.Equal(90, kq.LechTien[0].Value.SoTien);
        }

        [Fact]
        public void Cung_ma_khac_chieu_la_hai_giao_dich_khac_nhau()
        {
            KetQuaHaiBen kq = DoiChieuCong.So(new List<GiaoDichDoiChieu> { Nap(A, 100) }, new List<GiaoDichDoiChieu> { Chi(A, 100) });
            Assert.Single(kq.ChiBenTrai);
            Assert.Single(kq.ChiBenPhai);
        }

        [Fact]
        public void Mot_ben_ghi_trung_ma_bi_lo_ra()
        {
            KetQuaHaiBen kq = DoiChieuCong.So(
                new List<GiaoDichDoiChieu> { Nap(A, 100), Nap(A, 100) },
                new List<GiaoDichDoiChieu> { Nap(A, 100) });
            Assert.Equal(1, kq.SoKhop);
            Assert.Single(kq.ChiBenTrai);
        }

        [Fact]
        public void Giao_dich_sat_nua_dem_co_o_ngay_khac_thi_khong_lech()
        {
            KetQuaHaiBen kq = DoiChieuCong.So(new List<GiaoDichDoiChieu> { Nap(A, 100), Nap(B, 70) }, new List<GiaoDichDoiChieu>());
            Dictionary<string, GiaoDichDoiChieu> ngayKhac = new Dictionary<string, GiaoDichDoiChieu>
            {
                { Nap(A, 100).Khoa, Nap(A, 100) },
                { Nap(B, 60).Khoa, Nap(B, 60) },
            };
            DoiChieuCong.GiaiThichKhacNgay(kq.ChiBenTrai, ngayKhac, kq.LechTien, true);

            // A: ngay khac, dung tien → het lech. B: ngay khac nhung khac tien → lech tien (cong 70, he thong 60).
            Assert.Empty(kq.ChiBenTrai);
            Assert.Single(kq.LechTien);
            Assert.Equal(70, kq.LechTien[0].Key.SoTien);
            Assert.Equal(60, kq.LechTien[0].Value.SoTien);
        }

        [Fact]
        public void Ngay_viet_nam_va_ma_viec_co_dinh()
        {
            Assert.Equal(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero), DoiChieuCong.BatDau(new DateOnly(2026, 12, 4)));
            Assert.Equal(new DateOnly(2026, 12, 5), DoiChieuCong.NgayCua(new DateTimeOffset(2026, 12, 4, 17, 30, 0, TimeSpan.Zero)));
            Assert.Equal(DoiChieuCong.MaViec("x"), DoiChieuCong.MaViec("x"));
            Assert.NotEqual(DoiChieuCong.MaViec("x"), DoiChieuCong.MaViec("y"));
        }
    }
}
