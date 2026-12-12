using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Chan qua "Danh sach labeler" (chan o moi du an cua nguoi thue) CUNG LUAT voi chan rieng trong du an (kien truc 3.68 / 3.74):
    /// Dang chay / Tam dung → huy moi bai ke ca bai da nop; Dang cham → van chan, bai da nop van duoc tinh (KHONG tu choi ca lenh);
    /// Hoan thanh / Da huy → chi chan. Phan khoa dong, transaction theo lo, hai ben cung luc can database that → E2E.
    /// </summary>
    public sealed class ChanTheoDanhSachTests
    {
        private static readonly DateTimeOffset Luc = DuAnMau.Luc;
        private static readonly int[] CacSoLo = new int[] { 3, 3, 1 };

        private static Attempt BaiDaNop(Guid projectId, Guid labelerId)
        {
            Attempt a = Attempt.BatDau(projectId, labelerId, new List<Guid> { Guid.NewGuid(), Guid.NewGuid() }, Luc, Luc.AddHours(48));
            a.Nop(0, 0, 2, null, null, null, Luc.AddHours(1));
            return a;
        }

        private static Attempt BaiDangLam(Guid projectId, Guid labelerId)
        {
            return Attempt.BatDau(projectId, labelerId, new List<Guid> { Guid.NewGuid() }, Luc, Luc.AddHours(48));
        }

        private static LabelingProject DangChay()
        {
            return DuAnMau.DangChay(null, null);
        }

        private static LabelingProject DangCham()
        {
            LabelingProject p = DangChay();
            p.BatDauCham(Luc.AddHours(2));
            return p;
        }

        /// <summary>Lam lai dung cac buoc cua QuanHeLabelerService.ChanMotDuAnAsync tren doi tuong mien (khong co DB).</summary>
        private static KetQuaHuyDoChan? ChanMotDuAn(LabelingProject duAn, ProjectMember m, IEnumerable<Attempt> bai, DateTimeOffset luc)
        {
            if (!m.ChanTheoDanhSach(luc))
            {
                return null;
            }

            return BaiLamRevoker.HuyKhiChan(duAn, bai, luc);
        }

        [Fact]
        public void Dang_chay_va_tam_dung_chan_thanh_vien_va_huy_moi_bai_ke_ca_bai_da_nop()
        {
            LabelingProject tamDung = DangChay();
            tamDung.TamDung(Luc.AddHours(2));
            foreach (LabelingProject duAn in new LabelingProject[] { DangChay(), tamDung })
            {
                Guid nguoi = Guid.NewGuid();
                ProjectMember m = ProjectMember.TaoThanhVien(duAn.Id, nguoi, MemberRole.Labeler, Luc);
                Attempt dangLam = BaiDangLam(duAn.Id, nguoi);
                Attempt daNop = BaiDaNop(duAn.Id, nguoi);

                KetQuaHuyDoChan? kq = ChanMotDuAn(duAn, m, new List<Attempt> { dangLam, daNop }, Luc.AddHours(5));

                Assert.NotNull(kq);
                Assert.Equal(1, kq!.DangLam);
                Assert.Equal(1, kq.DaNop);
                Assert.Equal(MemberState.Blocked, m.State);
                Assert.True(m.BlockedByOwnerList);
                Assert.Equal(AttemptState.VoidedByOwner, dangLam.State);
                Assert.Equal(AttemptState.VoidedByOwner, daNop.State);
            }
        }

        [Fact]
        public void Dang_cham_van_chan_nhung_bai_da_nop_van_duoc_tinh_va_khong_tu_choi_lenh()
        {
            LabelingProject duAn = DangCham();
            Guid nguoi = Guid.NewGuid();
            ProjectMember m = ProjectMember.TaoThanhVien(duAn.Id, nguoi, MemberRole.Labeler, Luc);
            Attempt daNop = BaiDaNop(duAn.Id, nguoi);

            // Chan RIENG trong du an bi 409 khi dang cham, nhung chan qua danh sach KHONG goi kiem tra do.
            Assert.NotNull(duAn.ChanChanThanhVien());
            KetQuaHuyDoChan? kq = ChanMotDuAn(duAn, m, new List<Attempt> { daNop }, Luc.AddHours(5));

            Assert.NotNull(kq);
            Assert.Equal(0, kq!.DangLam);
            Assert.Equal(0, kq.DaNop);
            Assert.Equal(MemberState.Blocked, m.State);
            Assert.True(m.BlockedByOwnerList);
            Assert.Equal(AttemptState.Submitted, daNop.State);
        }

        [Fact]
        public void Hoan_thanh_va_da_huy_chi_chan_khong_doi_bai_nao()
        {
            LabelingProject hoanThanh = DangCham();
            hoanThanh.HoanThanh(Luc.AddHours(3));
            LabelingProject daHuy = DangChay();
            daHuy.TamDung(Luc.AddHours(2));
            daHuy.Huy("doi y", Luc.AddHours(3));

            foreach (LabelingProject duAn in new LabelingProject[] { hoanThanh, daHuy })
            {
                Guid nguoi = Guid.NewGuid();
                ProjectMember m = ProjectMember.TaoThanhVien(duAn.Id, nguoi, MemberRole.Labeler, Luc);
                Attempt daNop = BaiDaNop(duAn.Id, nguoi);

                KetQuaHuyDoChan? kq = ChanMotDuAn(duAn, m, new List<Attempt> { daNop }, Luc.AddDays(2));

                Assert.NotNull(kq);
                Assert.Equal(0, kq!.DaNop);
                Assert.Equal(MemberState.Blocked, m.State);
                Assert.Equal(AttemptState.Submitted, daNop.State);
            }
        }

        [Fact]
        public void Thanh_vien_da_bi_chan_rieng_thi_giu_nguyen_va_khong_huy_gi_them()
        {
            LabelingProject duAn = DangChay();
            Guid nguoi = Guid.NewGuid();
            ProjectMember m = ProjectMember.TaoThanhVien(duAn.Id, nguoi, MemberRole.Labeler, Luc);
            m.Chan(Luc.AddHours(1));
            Attempt daNop = BaiDaNop(duAn.Id, nguoi);

            KetQuaHuyDoChan? kq = ChanMotDuAn(duAn, m, new List<Attempt> { daNop }, Luc.AddHours(5));

            Assert.Null(kq);
            Assert.False(m.BlockedByOwnerList);
            Assert.Equal(AttemptState.Submitted, daNop.State);
        }

        [Fact]
        public void Chay_lai_lenh_chan_khong_chan_hai_lan()
        {
            LabelingProject duAn = DangChay();
            Guid nguoi = Guid.NewGuid();
            ProjectMember m = ProjectMember.TaoThanhVien(duAn.Id, nguoi, MemberRole.Labeler, Luc);
            Attempt daNop = BaiDaNop(duAn.Id, nguoi);

            Assert.NotNull(ChanMotDuAn(duAn, m, new List<Attempt> { daNop }, Luc.AddHours(5)));
            Assert.Null(ChanMotDuAn(duAn, m, new List<Attempt> { daNop }, Luc.AddHours(6)));
            Assert.Equal(Luc.AddHours(5), m.UpdatedAt);
        }

        [Fact]
        public void Chia_lo_giu_thu_tu_id_va_moi_lo_toi_da_dung_co()
        {
            List<Guid> ds = Enumerable.Range(1, 7)
                .Select(i => new Guid(i, 0, 0, new byte[8]))
                .ToList();

            List<List<Guid>> lo = QuanHeLabelerService.ChiaLo(ds, 3);

            Assert.Equal(3, lo.Count);
            Assert.Equal(CacSoLo, lo.Select(x => x.Count).ToArray());
            Assert.Equal(ds, lo.SelectMany(x => x).ToList());
        }

        [Fact]
        public void Khong_co_du_an_van_co_mot_lo_rong_de_luu_dong_danh_sach_chan()
        {
            List<List<Guid>> lo = QuanHeLabelerService.ChiaLo(new List<Guid>(), QuanHeLabelerService.LoDuAnToiDa);

            Assert.Single(lo);
            Assert.Empty(lo[0]);
        }

        [Fact]
        public void Vua_du_mot_lo_thi_chi_mot_lo_va_co_lo_sai_la_loi()
        {
            List<Guid> ds = Enumerable.Range(1, QuanHeLabelerService.LoDuAnToiDa)
                .Select(i => new Guid(i, 0, 0, new byte[8]))
                .ToList();

            Assert.Single(QuanHeLabelerService.ChiaLo(ds, QuanHeLabelerService.LoDuAnToiDa));
            Assert.Throws<ArgumentOutOfRangeException>(() => QuanHeLabelerService.ChiaLo(ds, 0));
        }
    }
}
