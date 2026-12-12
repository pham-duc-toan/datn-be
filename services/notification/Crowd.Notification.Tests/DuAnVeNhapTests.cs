using System;
using Crowd.Contracts.Project;
using Crowd.Notification.Api.Consumers;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Tests
{
    /// <summary>project.returned_to_draft → thong bao cho nguoi thue (C15 / C16, kien truc 3.71).</summary>
    public sealed class DuAnVeNhapTests
    {
        private static ProjectReturnedToDraft Su(string by, string? lyDo)
        {
            return new ProjectReturnedToDraft
            {
                ProjectId = Guid.NewGuid(),
                OwnerId = Guid.NewGuid(),
                SubmissionRound = 1,
                By = by,
                Reason = lyDo,
            };
        }

        [Fact]
        public void Admin_tu_choi_thi_bao_kem_ly_do_ve_nhap_va_ky_quy_da_hoan()
        {
            ProjectReturnedToDraft su = Su(ProjectReturnedToDraft.ByAdminRejected, "Câu hỏi chưa rõ nghĩa.");
            NoiDung? n = ProjectReturnedToDraftProcessor.NoiDungCanBao(su);

            Assert.NotNull(n);
            Assert.Equal("Dự án bị từ chối", n!.TieuDe);
            Assert.StartsWith("Dự án bị từ chối: Câu hỏi chưa rõ nghĩa — đã về Nháp, tiền ký quỹ đã hoàn.", n.NoiDungChinh, StringComparison.Ordinal);
            Assert.Equal("/projects/" + su.ProjectId, n.DuongDan);
            Assert.Contains("back in Draft", n.TheoNgonNgu(NgonNgu.TiengAnh).NoiDungChinh, StringComparison.Ordinal);
        }

        [Fact]
        public void Qua_han_cho_duyet_thi_bao_ve_nhap_va_ky_quy_da_hoan()
        {
            NoiDung? n = ProjectReturnedToDraftProcessor.NoiDungCanBao(Su(ProjectReturnedToDraft.ByApprovalExpired, "Quá hạn chờ duyệt."));

            Assert.NotNull(n);
            Assert.Equal("Dự án chờ duyệt quá hạn", n!.TieuDe);
            Assert.Contains("đã về Nháp, tiền ký quỹ đã hoàn", n.NoiDungChinh, StringComparison.Ordinal);
        }

        [Fact]
        public void Nguoi_thue_tu_huy_gui_duyet_thi_khong_bao()
        {
            Assert.Null(ProjectReturnedToDraftProcessor.NoiDungCanBao(Su(ProjectReturnedToDraft.ByOwnerWithdrew, null)));
        }

        [Fact]
        public void Tu_choi_khong_ly_do_van_co_cau_hop_le()
        {
            NoiDung? n = ProjectReturnedToDraftProcessor.NoiDungCanBao(Su(ProjectReturnedToDraft.ByAdminRejected, null));

            Assert.NotNull(n);
            Assert.Contains("đã về Nháp", n!.NoiDungChinh, StringComparison.Ordinal);
        }
    }
}
