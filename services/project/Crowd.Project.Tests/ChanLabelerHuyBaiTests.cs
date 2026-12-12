using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Annotations;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// C25 + C26 (kien truc 3.68): chu du an chan labeler khi du an chua ket thuc → huy MOI bai cua nguoi do, ke ca bai da nop;
    /// dang cham thi khong cho chan; bai bi huy khong vao tap gui cham; ten du an an di khi du an da chan nguoi xem.
    /// Phan can database that (khoa dong, transaction, hai ben nop / chan cung luc) kiem bang E2E.
    /// </summary>
    public sealed class ChanLabelerHuyBaiTests
    {
        private static readonly DateTimeOffset Luc = DuAnMau.Luc;

        private static Attempt BaiMoi(Guid projectId, Guid labelerId)
        {
            return Attempt.BatDau(projectId, labelerId, new List<Guid> { Guid.NewGuid(), Guid.NewGuid() }, Luc, Luc.AddHours(48));
        }

        private static Attempt BaiDaNop(Guid projectId, Guid labelerId)
        {
            Attempt a = BaiMoi(projectId, labelerId);
            a.Nop(0, 0, 2, null, null, null, Luc.AddHours(1));
            return a;
        }

        private static LabelingProject DangChay()
        {
            return DuAnMau.DangChay(null, null);
        }

        private static LabelingProject TamDung()
        {
            LabelingProject p = DangChay();
            p.TamDung(Luc.AddHours(2));
            return p;
        }

        private static LabelingProject DangCham()
        {
            LabelingProject p = DangChay();
            p.BatDauCham(Luc.AddHours(2));
            return p;
        }

        private static LabelingProject HoanThanh()
        {
            LabelingProject p = DangCham();
            p.HoanThanh(Luc.AddHours(3));
            return p;
        }

        private static LabelingProject DaHuy()
        {
            LabelingProject p = TamDung();
            p.Huy("doi y", Luc.AddHours(3));
            return p;
        }

        private static ProjectDbContext TaoDb()
        {
            DbContextOptions<ProjectDbContext> options = new DbContextOptionsBuilder<ProjectDbContext>()
                .UseNpgsql("Host=khong-ket-noi;Database=x")
                .Options;
            return new ProjectDbContext(options);
        }

        // ---------------- C26: huy bai theo trang thai du an ----------------

        [Fact]
        public void Chan_luc_dang_chay_huy_ca_bai_dang_lam_lan_bai_da_nop()
        {
            LabelingProject duAn = DangChay();
            Guid nguoi = Guid.NewGuid();
            Attempt dangLam = BaiMoi(duAn.Id, nguoi);
            Attempt daNop = BaiDaNop(duAn.Id, nguoi);

            KetQuaHuyDoChan kq = BaiLamRevoker.HuyKhiChan(duAn, new List<Attempt> { dangLam, daNop }, Luc.AddHours(5));

            Assert.Equal(1, kq.DangLam);
            Assert.Equal(1, kq.DaNop);
            Assert.Equal(AttemptState.VoidedByOwner, dangLam.State);
            Assert.Equal(AttemptState.VoidedByOwner, daNop.State);
            Assert.Equal(Luc.AddHours(5), daNop.EndedAt);
        }

        [Fact]
        public void Chan_luc_tam_dung_cung_huy_ca_bai_da_nop()
        {
            LabelingProject duAn = TamDung();
            Attempt daNop = BaiDaNop(duAn.Id, Guid.NewGuid());

            KetQuaHuyDoChan kq = BaiLamRevoker.HuyKhiChan(duAn, new List<Attempt> { daNop }, Luc.AddHours(5));

            Assert.Equal(1, kq.DaNop);
            Assert.Equal(AttemptState.VoidedByOwner, daNop.State);
        }

        [Fact]
        public void Chan_khi_hoan_thanh_hoac_da_huy_chi_chan_khong_doi_bai_nao()
        {
            foreach (LabelingProject duAn in new LabelingProject[] { HoanThanh(), DaHuy() })
            {
                Guid nguoi = Guid.NewGuid();
                Attempt daNop = BaiDaNop(duAn.Id, nguoi);
                daNop.GhiKetQua(10, 9, 90, true, true, Luc.AddDays(1));
                Attempt hetHan = BaiMoi(duAn.Id, Guid.NewGuid());
                hetHan.HetHan(Luc.AddHours(48));

                Assert.Null(duAn.ChanChanThanhVien());
                KetQuaHuyDoChan kq = BaiLamRevoker.HuyKhiChan(duAn, new List<Attempt> { daNop, hetHan }, Luc.AddDays(2));

                Assert.Equal(0, kq.DangLam);
                Assert.Equal(0, kq.DaNop);
                Assert.Equal(AttemptState.Submitted, daNop.State);
                Assert.Equal(true, daNop.Passed);
                Assert.Equal(true, daNop.Rewarded);
                Assert.Equal(AttemptState.Expired, hetHan.State);
            }
        }

        [Fact]
        public void Chan_luc_dang_cham_bi_409_voi_ma_va_cau_giai_thich()
        {
            LabelingProject duAn = DangCham();

            RuleViolationException? loi = duAn.ChanChanThanhVien();

            Assert.NotNull(loi);
            Assert.Equal("dang_cham_khong_chan_duoc", loi!.Code);
            Assert.Equal("Dự án đang chấm — chặn sau khi chấm xong (bài đã nộp sẽ được tính).", loi.Message);
            RuleViolationException nem = Assert.Throws<RuleViolationException>(() => duAn.KiemTraChoChanThanhVien());
            Assert.Equal(loi.Code, nem.Code);
            Assert.False(duAn.ChanThiHuyBaiDaNop());
        }

        [Fact]
        public void Chan_duoc_o_moi_trang_thai_tru_dang_cham()
        {
            Assert.Null(DangChay().ChanChanThanhVien());
            Assert.Null(TamDung().ChanChanThanhVien());
            Assert.Null(HoanThanh().ChanChanThanhVien());
            Assert.Null(DaHuy().ChanChanThanhVien());
            Assert.True(DangChay().ChanThiHuyBaiDaNop());
            Assert.True(TamDung().ChanThiHuyBaiDaNop());
            Assert.False(HoanThanh().ChanThiHuyBaiDaNop());
            Assert.False(DaHuy().ChanThiHuyBaiDaNop());
        }

        [Fact]
        public void Co_BlockMember_trong_khoi_can_khop_ham_chan()
        {
            ProjectCanResponse dangCham = ProjectService.QuyenCuaChu(DangCham(), 0, Luc.AddHours(3));
            Assert.False(dangCham.BlockMember.Allowed);
            Assert.Equal("dang_cham_khong_chan_duoc", dangCham.BlockMember.Code);
            Assert.Contains("chặn sau khi chấm xong", dangCham.BlockMember.Reason);

            Assert.True(ProjectService.QuyenCuaChu(DangChay(), 0, Luc.AddHours(3)).BlockMember.Allowed);
            Assert.True(ProjectService.QuyenCuaChu(HoanThanh(), 0, Luc.AddHours(4)).BlockMember.Allowed);
        }

        [Fact]
        public void Huy_do_chu_chan_khong_dong_toi_bai_da_cham_va_giao_lai_khong_doi()
        {
            Guid pid = Guid.NewGuid();
            Attempt daCham = BaiDaNop(pid, Guid.NewGuid());
            daCham.GhiKetQua(10, 5, 50, false, false, Luc.AddDays(1));

            Assert.False(daCham.HuyDoChuChan(true, Luc.AddDays(2)));
            Assert.Equal(AttemptState.Submitted, daCham.State);

            Attempt daNop = BaiDaNop(pid, Guid.NewGuid());
            Assert.True(daNop.HuyDoChuChan(true, Luc.AddDays(2)));
            Assert.False(daNop.HuyDoChuChan(true, Luc.AddDays(3)));
            Assert.Equal(Luc.AddDays(2), daNop.EndedAt);
        }

        [Fact]
        public void Che_do_chi_huy_bai_dang_lam_giu_bai_da_nop()
        {
            Guid pid = Guid.NewGuid();
            Guid nguoi = Guid.NewGuid();
            Attempt dangLam = BaiMoi(pid, nguoi);
            Attempt daNop = BaiDaNop(pid, nguoi);

            KetQuaHuyDoChan kq = BaiLamRevoker.HuyDoChuChan(new List<Attempt> { dangLam, daNop }, false, Luc.AddHours(5));

            Assert.Equal(1, kq.DangLam);
            Assert.Equal(0, kq.DaNop);
            Assert.Equal(AttemptState.Submitted, daNop.State);
        }

        [Fact]
        public void Bai_bi_huy_khong_nop_duoc_va_khong_cham_duoc()
        {
            Attempt a = BaiMoi(Guid.NewGuid(), Guid.NewGuid());
            Assert.True(a.HuyDoChuChan(true, Luc.AddHours(1)));

            // Labeler nop dung luc chu du an chan: ben den sau nhan 409 voi ma rieng.
            RuleViolationException nop = Assert.Throws<RuleViolationException>(() => a.Nop(0, 0, 0, null, null, null, Luc.AddHours(2)));
            Assert.Equal("bai_bi_huy_do_chan", nop.Code);
            RuleViolationException cham = Assert.Throws<RuleViolationException>(() => a.GhiKetQua(1, 1, 100, true, true, Luc.AddDays(1)));
            Assert.Equal("bai_chua_nop", cham.Code);
            Assert.False(a.HetHan(Luc.AddHours(50)));
            Assert.False(a.Huy(Luc.AddHours(50)));
            Assert.Equal(AttemptState.VoidedByOwner, a.State);
        }

        [Fact]
        public void Lich_su_bai_ghi_su_kien_bi_huy_sau_su_kien_nop()
        {
            Attempt daNop = BaiDaNop(Guid.NewGuid(), Guid.NewGuid());
            daNop.HuyDoChuChan(true, Luc.AddHours(5));

            IReadOnlyList<SuKienBai> ls = LichSuBai.Tu(daNop);

            Assert.Equal(new string[] { SuKienBai.DaNop, SuKienBai.BiHuy }, ls.Select(x => x.Action).ToArray());
            Assert.Equal(Luc.AddHours(5), ls[1].At);
            Assert.Contains("không được tính", ls[1].Note);

            Attempt dangLam = BaiMoi(Guid.NewGuid(), Guid.NewGuid());
            dangLam.HuyDoChuChan(true, Luc.AddHours(5));
            Assert.Equal(new string[] { SuKienBai.BiHuy }, LichSuBai.Tu(dangLam).Select(x => x.Action).ToArray());
        }

        [Fact]
        public void Nhan_cua_bai_bi_huy_la_Excluded_khong_bao_gio_Accepted()
        {
            Attempt daNop = BaiDaNop(Guid.NewGuid(), Guid.NewGuid());
            Assert.Equal(AnnotationStatus.Submitted, LabelAnnotation.TrangThai(LabelSource.Professional, daNop));

            daNop.HuyDoChuChan(true, Luc.AddHours(5));

            Assert.Equal(AnnotationStatus.Excluded, LabelAnnotation.TrangThai(LabelSource.Professional, daNop));
            // Nhan cong link khong thuoc bai nao nen khong bi anh huong.
            Assert.Equal(AnnotationStatus.Accepted, LabelAnnotation.TrangThai(LabelSource.LinkGateway, null));
        }

        // ---------------- Tap gui cham / quality ----------------

        [Fact]
        public void Tap_bai_gui_cham_chi_lay_bai_Submitted_khong_co_bai_bi_huy()
        {
            using ProjectDbContext db = TaoDb();

            string sql = LamBaiQueries.BaiDaNopTinhDuoc(db, Guid.NewGuid()).ToQueryString();

            Assert.Contains("'Submitted'", sql);
            Assert.DoesNotContain("VoidedByOwner", sql);
            Assert.DoesNotContain("'InProgress'", sql);
        }

        [Fact]
        public void Bai_bi_huy_khong_the_vao_ket_qua_cham_vi_chi_cham_bai_da_nop()
        {
            Attempt a = BaiDaNop(Guid.NewGuid(), Guid.NewGuid());
            a.HuyDoChuChan(true, Luc.AddHours(5));

            Assert.NotEqual(AttemptState.Submitted, a.State);
            Assert.Throws<RuleViolationException>(() => a.GhiKetQua(10, 9, 90, true, true, Luc.AddDays(1)));
        }

        // ---------------- C25: ten du an trong "Bai lam cua toi" ----------------

        [Fact]
        public void Du_an_da_chan_nguoi_xem_thi_ten_null_va_khong_co_link_nhung_van_giu_dong_bai()
        {
            LabelingProject duAn = DangChay();
            Attempt a = BaiDaNop(duAn.Id, Guid.NewGuid());

            AttemptSummary biChan = LamBaiService.TaoTomTat(a, duAn, true, 2);
            Assert.Null(biChan.ProjectName);
            Assert.False(biChan.ProjectAvailable);
            Assert.Equal(a.Id, biChan.AttemptId);
            Assert.Equal(duAn.Id, biChan.ProjectId);
            Assert.Equal("submitted", biChan.State);

            AttemptSummary binhThuong = LamBaiService.TaoTomTat(a, duAn, false, 2);
            Assert.Equal(duAn.Name, binhThuong.ProjectName);
            Assert.True(binhThuong.ProjectAvailable);
        }

        [Fact]
        public void Du_an_khong_con_ton_tai_cung_giu_dong_bai_voi_ten_null()
        {
            Attempt a = BaiMoi(Guid.NewGuid(), Guid.NewGuid());

            AttemptSummary s = LamBaiService.TaoTomTat(a, null, false, 0);

            Assert.Null(s.ProjectName);
            Assert.False(s.ProjectAvailable);
            Assert.Equal(0, s.RewardVnd);
        }

        [Fact]
        public void Bai_bi_huy_do_chan_hien_trang_thai_voidedByOwner_o_phia_labeler()
        {
            LabelingProject duAn = DangChay();
            Attempt a = BaiDaNop(duAn.Id, Guid.NewGuid());
            a.HuyDoChuChan(true, Luc.AddHours(5));

            AttemptSummary s = LamBaiService.TaoTomTat(a, duAn, true, 2);

            Assert.Equal("voidedByOwner", s.State);
            Assert.Equal(Luc.AddHours(5), s.EndedAt);
            Assert.Null(s.Rewarded);
        }

        // ---------------- Cho / danh sach: du an chan nguoi goi bi an ----------------

        [Fact]
        public void Danh_sach_du_an_nguoi_goi_xem_duoc_loai_du_an_da_chan_ho()
        {
            using ProjectDbContext db = TaoDb();
            ProjectAccessService access = new ProjectAccessService(db);
            DefaultHttpContext http = new DefaultHttpContext();
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                new Claim[] { new Claim(CrowdClaims.Subject, Guid.NewGuid().ToString()) }, "test"));
            Caller labeler = Caller.TuHttp(http, ActorRole.Labeler);

            string sql = access.XemDuoc(labeler).ToQueryString();

            Assert.Contains("project_members", sql);
            Assert.Contains("'Blocked'", sql);
        }
    }
}
