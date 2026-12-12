using System;
using Crowd.BuildingBlocks.Storage;
using Xunit;

namespace Crowd.BuildingBlocks.Tests.Storage
{
    /// <summary>
    /// Han cua link xem: noi khong co API lay lai link (bai test dau vao, phien vuot link) xin link song toi het bai / phien,
    /// tran 1 gio; khong bao gio ngan hon han thuong.
    /// </summary>
    public sealed class HanLinkXemTests
    {
        private static readonly DateTimeOffset BayGio = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
        private static readonly TimeSpan HanThuong = TimeSpan.FromMinutes(5);

        [Fact]
        public void Khong_xin_them_thi_la_han_thuong()
        {
            Assert.Equal(BayGio.AddMinutes(5), MediaLinks.TinhHetHan(BayGio, HanThuong, null));
        }

        [Fact]
        public void Bai_test_30_phut_thi_link_song_30_phut()
        {
            Assert.Equal(BayGio.AddMinutes(30), MediaLinks.TinhHetHan(BayGio, HanThuong, BayGio.AddMinutes(30)));
        }

        [Fact]
        public void Xin_qua_1_gio_thi_chi_1_gio()
        {
            Assert.Equal(BayGio.AddHours(1), MediaLinks.TinhHetHan(BayGio, HanThuong, BayGio.AddHours(48)));
        }

        [Fact]
        public void Bai_sap_het_han_van_giu_han_thuong()
        {
            Assert.Equal(BayGio.AddMinutes(5), MediaLinks.TinhHetHan(BayGio, HanThuong, BayGio.AddMinutes(1)));
        }
    }
}
