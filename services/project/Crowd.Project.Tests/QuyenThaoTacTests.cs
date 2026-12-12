using System;
using System.Collections.Generic;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Khoi `can` cua GET /projects/{id}: o MOI trang thai, MOI thao tac — co "duoc" thi lenh that chay qua, co "khong"
    /// thi lenh that bi chan voi DUNG ma loi. Giao dien chi doc co, nen co ma lech lenh la giao dien sai.
    /// </summary>
    public sealed class QuyenThaoTacTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        private static readonly Guid Owner = Guid.CreateVersion7();

        private static LabelingProject Nhap()
        {
            LabelingProject p = LabelingProject.Tao(Owner, "Phan loai cho meo", "mo ta", Modalities.Image, ProjectVisibility.Public, Luc, QuyDinhMau.DuAn);
            p.DatLabelSchema(LabelingProjectTests.PhanLoaiAnh("cho", "meo"), Luc);
            p.DatCauHinhGia(100000, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn);
            return p;
        }

        private static LabelingProject ChoKyQuy()
        {
            LabelingProject p = Nhap();
            p.YeuCauPublish(100, 0, 30, false, QuyDinhMau.DuAn, null, Luc);
            return p;
        }

        private static LabelingProject ChoDuyet()
        {
            LabelingProject p = ChoKyQuy();
            p.XacNhanDaKyQuy(Luc);
            return p;
        }

        private static LabelingProject DangChay()
        {
            LabelingProject p = ChoDuyet();
            p.Duyet(Luc);
            return p;
        }

        private static LabelingProject TamDung()
        {
            LabelingProject p = DangChay();
            p.TamDung(Luc);
            return p;
        }

        private static LabelingProject DaYeuCauKetThuc()
        {
            LabelingProject p = DangChay();
            p.YeuCauKetThucSom(Luc);
            return p;
        }

        private static LabelingProject DangCham()
        {
            LabelingProject p = DangChay();
            p.BatDauCham(Luc);
            return p;
        }

        private static LabelingProject HoanThanh()
        {
            LabelingProject p = DangCham();
            p.HoanThanh(Luc);
            return p;
        }

        private static LabelingProject HuyLucNhap()
        {
            LabelingProject p = Nhap();
            p.Huy("doi y", Luc);
            return p;
        }

        private static LabelingProject HuySauDuyet()
        {
            LabelingProject p = TamDung();
            p.Huy("doi y", Luc);
            return p;
        }

        /// <summary>Tam dung, nhung han chot da qua luc xem (Tiep tuc bi chan vi han chot).</summary>
        private static readonly DateTimeOffset SauHanChot = Luc.AddDays(31);

        public static IEnumerable<object[]> TrangThai()
        {
            yield return new object[] { "nhap" };
            yield return new object[] { "cho_ky_quy" };
            yield return new object[] { "cho_duyet" };
            yield return new object[] { "dang_chay" };
            yield return new object[] { "tam_dung" };
            yield return new object[] { "tam_dung_qua_han" };
            yield return new object[] { "da_yeu_cau_ket_thuc" };
            yield return new object[] { "dang_cham" };
            yield return new object[] { "hoan_thanh" };
            yield return new object[] { "huy_luc_nhap" };
            yield return new object[] { "huy_sau_duyet" };
        }

        private static LabelingProject Dung(string ten)
        {
            switch (ten)
            {
                case "nhap":
                    return Nhap();
                case "cho_ky_quy":
                    return ChoKyQuy();
                case "cho_duyet":
                    return ChoDuyet();
                case "dang_chay":
                    return DangChay();
                case "tam_dung":
                case "tam_dung_qua_han":
                    return TamDung();
                case "da_yeu_cau_ket_thuc":
                    return DaYeuCauKetThuc();
                case "dang_cham":
                    return DangCham();
                case "hoan_thanh":
                    return HoanThanh();
                case "huy_luc_nhap":
                    return HuyLucNhap();
                case "huy_sau_duyet":
                    return HuySauDuyet();
                default:
                    throw new ArgumentOutOfRangeException(nameof(ten));
            }
        }

        /// <summary>Lenh that cua tung muc trong khoi `can` (doi so hop le — chi con luat trang thai co the chan).</summary>
        private static Dictionary<string, Action<LabelingProject, DateTimeOffset>> Lenh()
        {
            Dictionary<string, Action<LabelingProject, DateTimeOffset>> d = new Dictionary<string, Action<LabelingProject, DateTimeOffset>>();
            d["EditInfo"] = (p, luc) => p.CapNhatThongTin("Ten moi du an", "mo ta", ProjectVisibility.Public, luc, QuyDinhMau.DuAn);
            d["EditSchema"] = (p, luc) => p.DatLabelSchema(LabelingProjectTests.PhanLoaiAnh("cho", "ga"), luc);
            d["EditPricing"] = (p, luc) => p.DatCauHinhGia(100000, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn);
            d["EditChannels"] = (p, luc) => p.DatKenhPhanPhoi(true, false, false, null, null, luc);
            d["EditEligibility"] = (p, luc) => p.DatDieuKienThamGia(null, null, false, 10, 80, luc, QuyDinhMau.DuAn);
            d["EditProtection"] = (p, luc) => p.DatBaoVe(false, null, false, null, false, luc);
            d["Upload"] = (p, luc) => p.KiemTraCoTheNapDuLieu();
            d["EditGold"] = (p, luc) => p.KiemTraCoTheSuaCauHoiVang();
            d["Publish"] = (p, luc) => p.YeuCauPublish(100, 0, 30, false, QuyDinhMau.DuAn, null, Luc);
            d["EditTags"] = (p, luc) => p.DatNhan(null, null, luc);
            d["EditPreview"] = (p, luc) => p.DatXemTruoc(false, luc);
            d["EditRetention"] = (p, luc) => p.DatXoaFileSauKhiDong(true, luc);
            d["Pause"] = (p, luc) => p.TamDung(luc);
            d["Resume"] = (p, luc) => p.TiepTuc(luc);
            d["FinishEarly"] = (p, luc) => p.YeuCauKetThucSom(luc);
            d["WithdrawSubmission"] = (p, luc) => p.RutGuiDuyet(luc);
            d["Cancel"] = (p, luc) => p.Huy("ly do", luc);
            d["Delete"] = (p, luc) =>
            {
                // Xoa han (Nhap / huy truoc publish) la viec cua service; con lai la "an voi chu".
                if (!p.XoaHanDuoc())
                {
                    p.AnVoiChu(luc);
                }
            };
            d["AddMembers"] = (p, luc) => p.KiemTraChoThemThanhVien();
            d["BlockMember"] = (p, luc) => p.KiemTraChoChanThanhVien();
            return d;
        }

        private static ThaoTacResponse Co(ProjectCanResponse can, string ten)
        {
            object? v = typeof(ProjectCanResponse).GetProperty(ten)!.GetValue(can);
            return (ThaoTacResponse)v!;
        }

        [Theory]
        [MemberData(nameof(TrangThai))]
        public void Co_khop_lenh_o_moi_trang_thai(string trangThai)
        {
            DateTimeOffset luc = trangThai == "tam_dung_qua_han" ? SauHanChot : Luc;
            ProjectCanResponse can = ProjectService.QuyenCuaChu(Dung(trangThai), 0, luc);

            foreach (KeyValuePair<string, Action<LabelingProject, DateTimeOffset>> lenh in Lenh())
            {
                ThaoTacResponse co = Co(can, lenh.Key);
                LabelingProject p = Dung(trangThai);
                RuleViolationException? loi = null;
                try
                {
                    lenh.Value(p, luc);
                }
                catch (RuleViolationException ex)
                {
                    loi = ex;
                }

                Assert.True(co.Allowed == (loi == null),
                    trangThai + " / " + lenh.Key + ": co " + co.Allowed + " nhung lenh " + (loi == null ? "chay qua" : "bi chan (" + loi.Code + ")"));
                if (loi != null)
                {
                    Assert.Equal(loi.Code, co.Code);
                    Assert.Equal(loi.Message, co.Reason);
                }
                else
                {
                    Assert.Null(co.Reason);
                }
            }
        }

        [Fact]
        public void Cho_duyet_chi_con_huy_gui_duyet_doi_the_xem_truoc_luu_file()
        {
            ProjectCanResponse can = ProjectService.QuyenCuaChu(ChoDuyet(), 0, Luc);

            Assert.False(can.EditInfo.Allowed);
            Assert.False(can.EditPricing.Allowed);
            Assert.False(can.EditGold.Allowed);
            Assert.False(can.Upload.Allowed);
            Assert.False(can.AddMembers.Allowed);
            Assert.False(can.Delete.Allowed);
            Assert.True(can.WithdrawSubmission.Allowed);
            Assert.False(can.Cancel.Allowed);
            Assert.Equal("dang_gui_duyet_dung_huy_gui_duyet", can.Cancel.Code);
            Assert.True(can.EditTags.Allowed);
            Assert.True(can.EditPreview.Allowed);
            Assert.True(can.EditRetention.Allowed);
            Assert.Contains("Chờ duyệt", can.EditPricing.Reason);
        }

        [Fact]
        public void Huy_gui_duyet_mo_o_cho_ky_quy_va_cho_duyet_con_nhap_thi_chi_huy_du_an()
        {
            Assert.True(ProjectService.QuyenCuaChu(ChoKyQuy(), 0, Luc).WithdrawSubmission.Allowed);
            Assert.True(ProjectService.QuyenCuaChu(ChoDuyet(), 0, Luc).WithdrawSubmission.Allowed);

            ProjectCanResponse nhap = ProjectService.QuyenCuaChu(Nhap(), 0, Luc);
            Assert.False(nhap.WithdrawSubmission.Allowed);
            Assert.True(nhap.Cancel.Allowed);

            Assert.False(ProjectService.QuyenCuaChu(DangChay(), 0, Luc).WithdrawSubmission.Allowed);
        }

        [Fact]
        public void Tam_dung_da_co_bai_nop_thi_khong_huy_duoc()
        {
            ProjectCanResponse can = ProjectService.QuyenCuaChu(TamDung(), 3, Luc);

            Assert.False(can.Cancel.Allowed);
            Assert.Equal("da_co_bai_nop", can.Cancel.Code);
            Assert.Contains("3 bài nộp", can.Cancel.Reason);
            Assert.True(can.FinishEarly.Allowed);
        }

        [Fact]
        public void Dang_chay_huy_bao_tam_dung_truoc()
        {
            ProjectCanResponse can = ProjectService.QuyenCuaChu(DangChay(), 0, Luc);

            Assert.False(can.Cancel.Allowed);
            Assert.Equal("can_tam_dung_truoc", can.Cancel.Code);
        }
    }
}
