using System;
using Crowd.Contracts.Project;
using Crowd.Notification.Api.Consumers;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Tests
{
    /// <summary>member.blocked → thong bao cho labeler bi chu du an chan (kien truc 3.68).</summary>
    public sealed class BiChanKhoiDuAnTests
    {
        private static MemberBlocked Su(string? via, string? ten, int? soBaiHuy)
        {
            return new MemberBlocked
            {
                ProjectId = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                Via = via,
                ProjectName = ten,
                VoidedSubmittedCount = soBaiHuy,
            };
        }

        [Fact]
        public void Chi_bao_khi_chu_du_an_chan_rieng_trong_du_an()
        {
            Assert.True(MemberBlockedProcessor.CanBao(Su(MemberBlockedVia.Project, "X", 0)));
            // Chan lan theo danh sach chan cua nguoi thue, ban tin cu khong co via: khong bao tung du an.
            Assert.False(MemberBlockedProcessor.CanBao(Su(MemberBlockedVia.OwnerList, "X", null)));
            Assert.False(MemberBlockedProcessor.CanBao(Su(null, null, null)));
        }

        [Fact]
        public void Co_bai_da_nop_bi_huy_thi_noi_ro_khong_duoc_tinh()
        {
            NoiDung n = NoiDungThongBao.BiChanKhoiDuAn("Gán nhãn chó mèo", 1);

            Assert.Equal("Bạn đã bị chủ dự án chặn khỏi dự án “Gán nhãn chó mèo”; bài đã nộp không được tính.", n.NoiDungChinh);
            Assert.Equal("Bạn đã bị chặn khỏi dự án", n.TieuDe);
            Assert.Equal("/viec-cua-toi", n.DuongDan);
            NoiDung en = n.TheoNgonNgu(NgonNgu.TiengAnh);
            Assert.NotEqual(n.TieuDe, en.TieuDe);
            Assert.Contains("will not be counted", en.NoiDungChinh, StringComparison.Ordinal);
        }

        [Fact]
        public void Khong_co_bai_nao_bi_huy_thi_khong_noi_ve_bai_da_nop()
        {
            Assert.Equal("Bạn đã bị chủ dự án chặn khỏi dự án “X”.", NoiDungThongBao.BiChanKhoiDuAn("X", 0).NoiDungChinh);
            Assert.Equal("Bạn đã bị chủ dự án chặn khỏi dự án.", NoiDungThongBao.BiChanKhoiDuAn(null, null).NoiDungChinh);
        }

        private static OwnerBlocklistChanged DanhSach(bool chan, int? soDuAn, int? soBaiHuy)
        {
            return new OwnerBlocklistChanged
            {
                OwnerId = Guid.NewGuid(),
                LabelerId = Guid.NewGuid(),
                Blocked = chan,
                ProjectCount = soDuAn,
                VoidedSubmittedCount = soBaiHuy,
            };
        }

        [Fact]
        public void Chan_theo_danh_sach_chi_bao_mot_lan_gop_khi_vua_chan_va_co_du_an_bi_chan()
        {
            Assert.True(OwnerBlocklistChangedProcessor.CanBao(DanhSach(true, 3, 2)));
            Assert.True(OwnerBlocklistChangedProcessor.CanBao(DanhSach(true, 1, 0)));
            // Chua tham gia du an nao cua nguoi thue / bo chan / ban tin cu khong co so du an: khong bao.
            Assert.False(OwnerBlocklistChangedProcessor.CanBao(DanhSach(true, 0, 0)));
            Assert.False(OwnerBlocklistChangedProcessor.CanBao(DanhSach(false, null, null)));
            Assert.False(OwnerBlocklistChangedProcessor.CanBao(DanhSach(true, null, null)));
        }

        [Fact]
        public void Thong_bao_gop_noi_so_du_an_va_chi_noi_bai_da_nop_khi_co_bai_bi_huy()
        {
            NoiDung co = NoiDungThongBao.BiNguoiThueChan(3, 2);
            Assert.Equal("Bạn đã bị người thuê chặn", co.TieuDe);
            Assert.Equal("Một người thuê đã chặn bạn: bạn không còn vào được 3 dự án của họ; bài đã nộp ở các dự án chưa kết thúc không được tính.", co.NoiDungChinh);
            Assert.Equal("/viec-cua-toi", co.DuongDan);

            NoiDung khong = NoiDungThongBao.BiNguoiThueChan(1, 0);
            Assert.Equal("Một người thuê đã chặn bạn: bạn không còn vào được 1 dự án của họ.", khong.NoiDungChinh);

            NoiDung en = co.TheoNgonNgu(NgonNgu.TiengAnh);
            Assert.Contains("3 projects", en.NoiDungChinh, StringComparison.Ordinal);
            Assert.Contains("will not be counted", en.NoiDungChinh, StringComparison.Ordinal);
        }
    }
}
