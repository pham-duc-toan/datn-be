using System;
using System.Security.Claims;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Settings;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Crowd.Settings;
using Microsoft.AspNetCore.Http;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Kien truc 3.70: cach cham la setting chung cua admin, CHOT vao du an luc dang. Truoc khi dang (Nhap) du an phai
    /// hien muc HIEN HANH cua setting (admin vua doi thi nguoi thue thay ngay); da dang thi giu muc da chot.
    /// </summary>
    public sealed class ThongSoChamHienThiTests
    {
        private static readonly DateTimeOffset Luc = DuAnMau.Luc;

        private static Caller NguoiThue()
        {
            DefaultHttpContext http = new DefaultHttpContext();
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                new Claim[] { new Claim(CrowdClaims.Subject, Guid.NewGuid().ToString()) }, "test"));
            return Caller.TuHttp(http, ActorRole.Business);
        }

        /// <summary>Admin doi 5 thong so cach cham: t 80 -> 70, bat lap suat tu 60%, lech so 0 -> 5%, F1 gop 0,8 -> 0,6.</summary>
        private static void AdminDoiSetting(SettingsStore store)
        {
            Assert.True(store.ApDung(SettingKeys.ProjectPassThresholdPercent, "70", 1));
            Assert.True(store.ApDung(SettingKeys.ProjectFillSlotsEnabled, "true", 1));
            Assert.True(store.ApDung(SettingKeys.ProjectFillSlotsMinPercent, "60", 1));
            Assert.True(store.ApDung(SettingKeys.LabelingNumberTolerancePercent, "5", 1));
            Assert.True(store.ApDung(SettingKeys.QualityConsensusMinF1, "0.6", 1));
        }

        private static LabelingProject DuAnNhap(SettingsStore store)
        {
            LabelingProject p = LabelingProject.Tao(
                Guid.NewGuid(), "Phan loai", "mo ta", Modalities.Image, ProjectVisibility.Public, Luc, QuyDinhTuSetting.DuAn(store));
            p.DatLabelSchema(DuAnMau.TapNhanAnh("cho", "meo"), Luc);
            p.DatCauHinhGia(100000, 5, Luc.AddDays(10), Luc, QuyDinhTuSetting.DuAn(store));
            return p;
        }

        [Fact]
        public void Du_an_Nhap_hien_muc_hien_hanh_khi_admin_doi_setting()
        {
            SettingsStore store = new SettingsStore();
            LabelingProject p = DuAnNhap(store);
            Assert.Equal(80, p.PassThresholdPercent);

            AdminDoiSetting(store);

            // Cot trong du an van la gia tri tam ghi luc tao...
            Assert.Equal(80, p.PassThresholdPercent);
            Assert.True(p.ThongSoChamChuaChot());

            // ...nhung moi noi tra ra ngoai phai theo setting luc nay.
            ThongSoCham dangDung = QuyDinhTuSetting.ThongSoChamCua(p, store);
            Assert.Equal(70, dangDung.NguongDatPhanTram);
            Assert.Equal(60, dangDung.SanLapSuatPhanTram);
            Assert.Equal(5, dangDung.SaiLechSoPhanTram);
            Assert.Equal(0.6, dangDung.F1GopToiThieu);

            ProjectResponse chiTiet = ProjectService.TaoResponse(p, NguoiThue(), null, dangDung);
            Assert.Equal(70, chiTiet.PassThresholdPercent);
            Assert.Equal(60, chiTiet.FillSlotsMinPercent);

            ProjectListItem dong = ProjectService.TaoListItem(p, NguoiThue(), dangDung);
            Assert.Equal(70, dong.PassThresholdPercent);
        }

        [Fact]
        public void Du_an_da_dang_giu_muc_da_chot_khi_admin_doi_setting()
        {
            SettingsStore store = new SettingsStore();
            LabelingProject p = DuAnNhap(store);
            p.YeuCauPublish(20, 0, 30, false, QuyDinhTuSetting.DuAn(store), null, Luc);
            Assert.False(p.ThongSoChamChuaChot());

            AdminDoiSetting(store);

            ThongSoCham dangDung = QuyDinhTuSetting.ThongSoChamCua(p, store);
            Assert.Equal(80, dangDung.NguongDatPhanTram);
            Assert.Null(dangDung.SanLapSuatPhanTram);
            Assert.Equal(0, dangDung.SaiLechSoPhanTram);
            Assert.Equal(0.8, dangDung.F1GopToiThieu);

            ProjectResponse chiTiet = ProjectService.TaoResponse(p, NguoiThue(), null, dangDung);
            Assert.Equal(80, chiTiet.PassThresholdPercent);
            Assert.Null(chiTiet.FillSlotsMinPercent);
            Assert.Equal(80, ProjectService.TaoListItem(p, NguoiThue(), dangDung).PassThresholdPercent);
        }

        [Fact]
        public void Du_an_Nhap_dang_lan_nua_chot_dung_muc_setting_luc_dang()
        {
            SettingsStore store = new SettingsStore();
            LabelingProject p = DuAnNhap(store);
            AdminDoiSetting(store);

            // Hien truoc khi dang va gia tri chot luc dang la CUNG mot muc (khong lech giua "thay" va "duoc cham").
            ThongSoCham truocKhiDang = QuyDinhTuSetting.ThongSoChamCua(p, store);
            p.YeuCauPublish(20, 0, 30, false, QuyDinhTuSetting.DuAn(store), null, Luc);
            ThongSoCham saoKhiDang = QuyDinhTuSetting.ThongSoChamCua(p, store);

            Assert.Equal(truocKhiDang.NguongDatPhanTram, saoKhiDang.NguongDatPhanTram);
            Assert.Equal(truocKhiDang.SanLapSuatPhanTram, saoKhiDang.SanLapSuatPhanTram);
            Assert.Equal(truocKhiDang.SaiLechSoPhanTram, saoKhiDang.SaiLechSoPhanTram);
            Assert.Equal(truocKhiDang.F1GopToiThieu, saoKhiDang.F1GopToiThieu);
        }
    }
}
