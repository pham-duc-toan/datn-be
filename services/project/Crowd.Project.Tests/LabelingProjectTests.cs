using System;
using System.Collections.Generic;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// May trang thai du an — test THUAN, khong database, khong HTTP. Day chinh
    /// la ly do project-svc tach Domain thanh project rieng.
    ///
    /// Du an lam trung tam (docs 3.18): tien theo CA DU AN (thuong moi nguoi dat x so suat), nguong t
    /// (setting chung), dong thu bai → Dang cham → Hoan thanh.
    /// </summary>
    public sealed class LabelingProjectTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        private static readonly Guid Owner = Guid.CreateVersion7();

        /// <summary>Phi nen tang 30% nhu vi du trong VD-M-15.</summary>
        private const int Phi = 30;

        private static LabelingProject DuAnMoi()
        {
            return LabelingProject.Tao(Owner, "Phan loai cho meo", "mo ta", Modalities.Image, ProjectVisibility.Public, Luc, QuyDinhMau.DuAn);
        }

        /// <summary>Du an cau hinh day du: thuong 100.000d, 5 suat, nguong 80%.</summary>
        private static LabelingProject DuAnSanSang()
        {
            LabelingProject p = DuAnMoi();
            p.DatLabelSchema(PhanLoaiAnh("cho", "meo"), Luc);
            p.DatCauHinhGia(100000, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn);
            return p;
        }

        private static IReadOnlyList<string> Thieu(LabelingProject p, int soCauThat, int soVangTest)
        {
            return p.NhungGiConThieu(soCauThat, soVangTest, false, QuyDinhMau.DuAn, null, Luc);
        }

        private static void Publish(LabelingProject p, int soCauThat)
        {
            p.YeuCauPublish(soCauThat, 0, Phi, false, QuyDinhMau.DuAn, null, Luc);
        }

        private static LabelingProject DuAnDangChay()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            p.XacNhanDaKyQuy(Luc);
            p.Duyet(Luc);
            return p;
        }

        [Fact]
        public void Du_an_moi_o_trang_thai_Nhap_voi_mac_dinh_hop_ly()
        {
            LabelingProject p = DuAnMoi();

            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.True(p.AllowProfessional);
            Assert.False(p.WasEscrowed);

            // Nguong dat mac dinh 80% la setting chung (project.pass_threshold_percent), chot vao du an luc tao / dang.
            Assert.Equal(80, p.PassThresholdPercent);
        }

        /// <summary>Tap nhan anh mot cong cu phan loai "label".</summary>
        internal static LabelSchema PhanLoaiAnh(string a, string b)
        {
            return LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"question\":\"Anh nay la con gi?\",\"classes\":[\""
                + a + "\",\"" + b + "\"]}]}");
        }

        [Fact]
        public void Loai_du_lieu_phai_hop_le()
        {
            InvalidValueException ex = Assert.Throws<InvalidValueException>(() =>
                LabelingProject.Tao(Owner, "x", null, "hologram", ProjectVisibility.Public, Luc, QuyDinhMau.DuAn));

            Assert.Equal("loai_du_lieu_khong_hop_le", ex.Code);
        }

        [Fact]
        public void Tap_nhan_phai_cung_loai_du_lieu_voi_du_an()
        {
            LabelingProject p = LabelingProject.Tao(Owner, "van ban", null, Modalities.Text, ProjectVisibility.Public, Luc, QuyDinhMau.DuAn);

            InvalidValueException ex = Assert.Throws<InvalidValueException>(() => p.DatLabelSchema(PhanLoaiAnh("a", "b"), Luc));
            Assert.Equal("loai_du_lieu_khong_khop", ex.Code);

            // Cung loai thi nhan, ke ca nhieu cong cu.
            p.DatLabelSchema(
                LabelSchema.Doc(
                    "{\"modality\":\"text\",\"tools\":["
                    + "{\"name\":\"cam_xuc\",\"kind\":\"classification\",\"classes\":[\"vui\",\"buon\"]},"
                    + "{\"name\":\"thuc_the\",\"kind\":\"span\",\"classes\":[\"nguoi\",\"noi\"]}]}"),
                Luc);
            Assert.Equal(2, p.LabelSchema!.Tools.Count);
        }

        [Fact]
        public void Checklist_liet_ke_dung_nhung_gi_con_thieu()
        {
            IReadOnlyList<string> thieu = Thieu(DuAnMoi(), 0, 0);

            Assert.Contains("chua_co_tap_nhan", thieu);
            Assert.Contains("chua_cau_hinh_gia", thieu);
            Assert.Contains("chua_co_du_lieu", thieu);
        }

        [Fact]
        public void So_cau_toi_da_moi_du_an_vi_moi_labeler_lam_het()
        {
            LabelingProject p = DuAnSanSang();

            // QuyDinhMau: toi da 500 cau.
            Assert.Empty(Thieu(p, 500, 0));
            Assert.Contains("qua_nhieu_cau", Thieu(p, 501, 0));
        }

        /// <summary>Thong so cham cua mot "lan admin doi setting": t = 90, lap suat tu 60%, khung 0,7, lech so 10%.</summary>
        private static ThongSoCham SettingMoi()
        {
            return new ThongSoCham(90, 60, new Dictionary<string, double> { { "bbox", 0.7 } }, 10, 0.65);
        }

        [Fact]
        public void Thong_so_cham_chot_luc_dang_du_an_theo_setting_chung()
        {
            // Setting luc tao du an: t = 80, khong lap suat, lech so 0 (mac dinh catalog).
            LabelingProject p = DuAnSanSang();
            Assert.Equal(80, p.PassThresholdPercent);
            Assert.Null(p.FillSlotsMinPercent);
            Assert.Equal(0, p.NumberTolerancePercent);
            Assert.Equal(0.8, p.ConsensusMinF1);

            // Admin doi setting trong luc du an con Nhap: chua chot nen xem truoc theo setting moi...
            QuyDinhDuAn qdMoi = QuyDinhMau.DuAnVoi(SettingMoi());
            Assert.Equal(90, p.ThongSoChamDangDung(qdMoi.ThongSoChamHienHanh).NguongDatPhanTram);

            // ...va luc nguoi thue DANG du an thi chot dung setting luc do.
            p.YeuCauPublish(100, 0, Phi, false, qdMoi, null, Luc);
            Assert.Equal(90, p.PassThresholdPercent);
            Assert.Equal(60, p.FillSlotsMinPercent);
            Assert.Equal(10, p.NumberTolerancePercent);
            Assert.Equal(0.7, p.MatchThresholds["bbox"]);
            Assert.Equal(0.7, p.ThongSoChamDaChot().NguongKhop().Lay("bbox"));
            Assert.Equal(10, p.ThongSoChamDaChot().NguongKhop().SaiLechSoPhanTram);
            // F1 gop chot cung luc (3.74): quality-svc va gop ket qua giao nguoi thue dung gia tri nay.
            Assert.Equal(0.65, p.ConsensusMinF1);
            Assert.Equal(0.65, p.ThongSoChamDaChot().F1GopToiThieu);
        }

        [Fact]
        public void Du_an_dang_chay_giu_thong_so_cham_khi_admin_doi_setting_chi_du_an_dang_sau_dung_moi()
        {
            LabelingProject dangChay = DuAnDangChay();
            Assert.Equal(ProjectStatus.Running, dangChay.Status);
            Assert.Equal(80, dangChay.PassThresholdPercent);

            // Admin doi setting: du an dang chay van chi thay ban da chot (khong theo hienHanh), khong chot lai duoc.
            ThongSoCham moi = SettingMoi();
            Assert.Equal(80, dangChay.ThongSoChamDangDung(moi).NguongDatPhanTram);
            Assert.Null(dangChay.ThongSoChamDangDung(moi).SanLapSuatPhanTram);
            RuleViolationException chan = Assert.Throws<RuleViolationException>(() => dangChay.ChotThongSoCham(moi, Luc));
            Assert.Equal("khong_doi_thong_so_cham", chan.Code);
            Assert.Equal(80, dangChay.PassThresholdPercent);
            Assert.Equal(0.8, dangChay.ConsensusMinF1);

            // Du an dang SAU khi doi setting dung ban moi.
            LabelingProject sau = DuAnSanSang();
            sau.YeuCauPublish(100, 0, Phi, false, QuyDinhMau.DuAnVoi(moi), null, Luc);
            Assert.Equal(90, sau.PassThresholdPercent);
            Assert.Equal(80, dangChay.PassThresholdPercent);
        }

        [Fact]
        public void Bi_tu_choi_ve_Nhap_roi_dang_lai_thi_chot_lai_theo_setting_luc_do()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            Assert.Equal(80, p.PassThresholdPercent);

            p.KyQuyBiTuChoi("het tien", Luc);
            Assert.Equal(ProjectStatus.Draft, p.Status);

            p.YeuCauPublish(100, 0, Phi, false, QuyDinhMau.DuAnVoi(SettingMoi()), null, Luc);
            Assert.Equal(90, p.PassThresholdPercent);
        }

        [Fact]
        public void Thong_so_cham_kiem_gia_tri_nguong_dat_1_den_100_va_san_lap_suat_tu_0_den_nguong_dat()
        {
            Dictionary<string, double> khong = new Dictionary<string, double>();

            Assert.Equal("nguong_dat_khong_hop_le", Assert.Throws<InvalidValueException>(() => new ThongSoCham(0, null, khong, 0)).Code);
            Assert.Throws<InvalidValueException>(() => new ThongSoCham(101, null, khong, 0));
            Assert.Equal("san_lap_suat_khong_hop_le", Assert.Throws<InvalidValueException>(() => new ThongSoCham(80, 81, khong, 0)).Code);
            Assert.Throws<InvalidValueException>(() => new ThongSoCham(80, -1, khong, 0));
            Assert.Throws<InvalidValueException>(() => new ThongSoCham(80, null, khong, -0.5));

            Assert.Equal("f1_gop_khong_hop_le", Assert.Throws<InvalidValueException>(() => new ThongSoCham(80, null, khong, 0, 1.5)).Code);
            Assert.Throws<InvalidValueException>(() => new ThongSoCham(80, null, khong, 0, -0.1));
            Assert.Equal(0, new ThongSoCham(80, null, khong, 0, 0).F1GopToiThieu);
            Assert.Equal(ThongSoCham.F1GopMacDinh, new ThongSoCham(80, null, khong, 0).F1GopToiThieu);

            ThongSoCham t = new ThongSoCham(80, 80, khong, 0);
            Assert.Equal(80, t.SanLapSuatPhanTram);
        }

        [Fact]
        public void Nguoi_thue_khong_con_khoang_nguong_dat_nen_khong_co_loi_nguong_ngoai_khoang()
        {
            LabelingProject p = DuAnSanSang();
            Assert.DoesNotContain("nguong_dat_ngoai_khoang", Thieu(p, 100, 0));
        }

        [Fact]
        public void Han_chot_toi_da_kiem_luc_dat_gia_va_luc_publish()
        {
            // Mac dinh project.max_duration_days = 30 (khong gioi han nguoi lam nen thu bai chi dong khi het han — 3.38).
            LabelingProject p = DuAnMoi();
            InvalidValueException xa = Assert.Throws<InvalidValueException>(() =>
                p.DatCauHinhGia(100000, 5, Luc.AddDays(31), Luc, QuyDinhMau.DuAn));
            Assert.Equal("han_chot_qua_xa", xa.Code);

            // Dat dung 30 ngay roi de nhap 10 ngay moi publish: con 20 ngay nen van qua; han tinh lai tu luc publish.
            LabelingProject sanSang = DuAnSanSang();
            Assert.DoesNotContain("han_chot_qua_xa", sanSang.NhungGiConThieu(100, 0, false, QuyDinhMau.DuAn, null, Luc.AddDays(10)));

            QuyDinhDuAn hep = new QuyDinhDuAn
            {
                DoDaiTenToiDa = 200,
                DoDaiMoTaToiDa = 5000,
                ThongSoChamHienHanh = QuyDinhMau.ThongSoCham,
                SoCauToiDa = 500,
                SoSuatToiThieu = 3,
                SoSuatToiDa = 50,
                SoCauTestMacDinh = 10,
                NguongDauMacDinh = 80,
                SoCauTestToiDa = 500,
                HanChotToiDaNgay = 7,
            };
            Assert.Contains("han_chot_qua_xa", sanSang.NhungGiConThieu(100, 0, false, hep, null, Luc));
        }

        [Fact]
        public void Xem_truoc_mac_dinh_bat_va_khong_hien_khi_nda_hoac_rieng_tu()
        {
            // P1 (kien truc 3.39): mac dinh bat; he thong tu lay mau. NDA / nhay cam / rieng tu thi khong hien du co bat.
            LabelingProject p = DuAnSanSang();
            Assert.True(p.PreviewEnabled);
            Assert.True(p.HienMauXemTruoc());

            p.DatXemTruoc(false, Luc);
            Assert.False(p.HienMauXemTruoc());
            p.DatXemTruoc(true, Luc);
            Assert.True(p.HienMauXemTruoc());

            // Bat NDA → khong hien nua (co van giu), bat lai khi con NDA → loi; tat thi luon duoc.
            p.DatBaoVe(false, null, true, "Khong tiet lo du lieu.", false, Luc);
            Assert.True(p.PreviewEnabled);
            Assert.False(p.HienMauXemTruoc());
            Assert.Equal("xem_truoc_khi_co_nda", Assert.Throws<InvalidValueException>(() => p.DatXemTruoc(true, Luc)).Code);
            p.DatXemTruoc(false, Luc);
            Assert.False(p.PreviewEnabled);

            LabelingProject rieng = DuAnSanSang();
            rieng.CapNhatThongTin("Rieng", "mo ta", ProjectVisibility.Private, Luc, QuyDinhMau.DuAn);
            Assert.False(rieng.HienMauXemTruoc());
            Assert.Equal("xem_truoc_du_an_rieng_tu", rieng.LyDoKhongChoXemTruoc());
        }

        [Fact]
        public void So_suat_va_thuong_toi_thieu()
        {
            LabelingProject p = DuAnMoi();

            InvalidValueException it = Assert.Throws<InvalidValueException>(() =>
                p.DatCauHinhGia(100000, 2, Luc.AddDays(30), Luc, QuyDinhMau.DuAn));
            Assert.Equal("so_suat_khong_hop_le", it.Code);

            InvalidValueException re = Assert.Throws<InvalidValueException>(() =>
                p.DatCauHinhGia(999, 5, Luc.AddDays(30), Luc, QuyDinhMau.DuAn));
            Assert.Equal("thuong_duoi_toi_thieu", re.Code);
        }

        [Fact]
        public void Ky_quy_bang_so_suat_nhan_thuong_cong_phi_cong_ngan_sach_cong_link()
        {
            LabelingProject p = DuAnSanSang();

            // 5 suat x (100.000 + 30.000 phi) = 650.000d — khong phu thuoc so cau.
            Assert.Equal(650000, p.ChiPhiUocTinhVnd(Phi));

            p.DatKenhPhanPhoi(true, true, false, 200, 50000, Luc);
            Assert.Equal(700000, p.ChiPhiUocTinhVnd(Phi));

            // Tat cong link → gia / ngan sach cong link ve 0.
            p.DatKenhPhanPhoi(true, false, false, 200, 50000, Luc);
            Assert.Equal(0, p.GateBudgetVnd);
            Assert.Equal(650000, p.ChiPhiUocTinhVnd(Phi));
        }

        [Fact]
        public void Don_gia_cong_link_do_admin_dat_va_chot_lai_luc_publish()
        {
            LabelingProject p = DuAnSanSang();
            p.DatKenhPhanPhoi(true, true, false, 1000, 50000, Luc);
            Assert.Equal(1000, p.GateUnitPriceVnd);

            // Admin doi setting sau khi nguoi thue bat kenh: luc publish gia duoc chot lai theo muc moi.
            p.GhimGiaCongLink(1500, Luc.AddHours(1));
            Assert.Equal(1500, p.GateUnitPriceVnd);

            Assert.Throws<InvalidValueException>(() => p.GhimGiaCongLink(0, Luc));

            // Khong bat cong link thi khong co gia de chot.
            LabelingProject khong = DuAnSanSang();
            khong.DatKenhPhanPhoi(true, false, false, null, null, Luc);
            khong.GhimGiaCongLink(1500, Luc);
            Assert.Equal(0, khong.GateUnitPriceVnd);
        }

        [Fact]
        public void Chi_xoa_han_duoc_du_an_nhap_hoac_da_huy_chua_tung_publish()
        {
            Assert.True(DuAnMoi().XoaHanDuoc());

            LabelingProject huyNhap = DuAnMoi();
            huyNhap.Huy("doi y", Luc);
            Assert.True(huyNhap.XoaHanDuoc());

            // Da publish (co tien ky quy) → khong xoa han duoc.
            LabelingProject daKyQuy = DuAnSanSang();
            Publish(daKyQuy, 100);
            daKyQuy.XacNhanDaKyQuy(Luc);
            Assert.False(daKyQuy.XoaHanDuoc());
            Assert.False(DuAnDangChay().XoaHanDuoc());

            // Da chay roi huy (tam dung truoc) → da tung publish, khong xoa han duoc.
            LabelingProject huySauKyQuy = DuAnDangChay();
            huySauKyQuy.TamDung(Luc);
            huySauKyQuy.Huy("khong lam nua", Luc);
            Assert.False(huySauKyQuy.XoaHanDuoc());

            // Bi tu choi ve Nhap roi huy → chua tung chay, ky quy da hoan → xoa han duoc.
            LabelingProject tuChoiRoiHuy = DuAnSanSang();
            Publish(tuChoiRoiHuy, 100);
            tuChoiRoiHuy.XacNhanDaKyQuy(Luc);
            tuChoiRoiHuy.TuChoiDuyet("sai de", Luc);
            tuChoiRoiHuy.Huy("khong lam nua", Luc);
            Assert.True(tuChoiRoiHuy.XoaHanDuoc());
        }

        [Fact]
        public void Du_an_da_ket_thuc_bi_xoa_thi_chi_an_voi_chu_du_an()
        {
            // Chua ket thuc (cho duyet / dang chay / dang cham) → chua xoa duoc.
            LabelingProject daKyQuy = DuAnSanSang();
            Publish(daKyQuy, 100);
            daKyQuy.XacNhanDaKyQuy(Luc);
            RuleViolationException loi = Assert.Throws<RuleViolationException>(() => daKyQuy.AnVoiChu(Luc));
            Assert.Equal("khong_the_xoa_du_an", loi.Code);

            LabelingProject p = DuAnDangChay();
            Assert.Throws<RuleViolationException>(() => p.AnVoiChu(Luc));
            p.BatDauCham(Luc.AddDays(1));
            Assert.Throws<RuleViolationException>(() => p.AnVoiChu(Luc));
            Assert.Null(p.HiddenByOwnerAt);

            // Hoan thanh → an, trang thai va du lieu giu nguyen; bam lai khong doi moc.
            p.HoanThanh(Luc.AddDays(4));
            p.AnVoiChu(Luc.AddDays(5));
            Assert.Equal(Luc.AddDays(5), p.HiddenByOwnerAt);
            Assert.Equal(ProjectStatus.Completed, p.Status);
            p.AnVoiChu(Luc.AddDays(6));
            Assert.Equal(Luc.AddDays(5), p.HiddenByOwnerAt);

            // Da huy sau khi ky quy → cung chi an.
            LabelingProject huySauKyQuy = DuAnDangChay();
            huySauKyQuy.TamDung(Luc);
            huySauKyQuy.Huy("khong lam nua", Luc);
            huySauKyQuy.AnVoiChu(Luc);
            Assert.Equal(Luc, huySauKyQuy.HiddenByOwnerAt);
        }

        [Fact]
        public void Bat_cong_link_ma_chua_dat_gia_thi_chua_publish_duoc()
        {
            LabelingProject p = DuAnSanSang();
            p.DatKenhPhanPhoi(true, true, false, null, null, Luc);

            Assert.Contains("chua_cau_hinh_cong_link", Thieu(p, 10, 0));
        }

        [Fact]
        public void Yeu_cau_test_thi_phai_du_cau_hoi_vang_cho_test()
        {
            LabelingProject p = DuAnSanSang();
            p.DatDieuKienThamGia(null, null, true, 10, 80, Luc, QuyDinhMau.DuAn);

            Assert.Contains("thieu_cau_hoi_vang_cho_test", Thieu(p, 100, 9));
            Assert.Empty(Thieu(p, 100, 10));
        }

        [Fact]
        public void Khong_co_cau_vang_kiem_tra_khong_con_canh_bao()
        {
            Assert.Empty(LabelingProject.CanhBao(null));
        }

        [Fact]
        public void Tap_nhan_co_cau_tra_loi_mo_thi_canh_bao_cham_lau()
        {
            LabelSchema coMo = LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"]},"
                + "{\"name\":\"mo_ta\",\"kind\":\"freeText\"}]}");
            LabelSchema khongMo = LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"]}]}");

            Assert.Contains("cham_cau_tra_loi_mo_lau", LabelingProject.CanhBao(coMo));
            Assert.Empty(LabelingProject.CanhBao(khongMo));
        }

        [Fact]
        public void Du_an_video_publish_duoc_khong_con_cho_chuan_bi_media()
        {
            // C23: bo watermark → khong con buoc media-svc cat HLS; khong con ma "video_dang_chuan_bi" / canh bao video loi.
            LabelingProject p = DuAnSanSang();

            Assert.DoesNotContain("video_dang_chuan_bi", p.NhungGiConThieu(100, 0, false, QuyDinhMau.DuAn, null, Luc));
            Assert.Empty(p.NhungGiConThieu(100, 0, false, QuyDinhMau.DuAn, null, Luc));
            Assert.DoesNotContain("video_khong_xu_ly_duoc", LabelingProject.CanhBao(null));
            Assert.Empty(LabelingProject.CanhBao(null));

            p.YeuCauPublish(100, 0, Phi, false, QuyDinhMau.DuAn, null, Luc);
            Assert.Equal(ProjectStatus.PendingEscrow, p.Status);
        }

        [Fact]
        public void Duong_di_hanh_phuc_cua_saga_Nhap_toi_Dang_chay()
        {
            LabelingProject p = DuAnSanSang();

            Publish(p, 100);
            Assert.Equal(ProjectStatus.PendingEscrow, p.Status);
            Assert.Equal(100, p.QuestionCount);

            p.XacNhanDaKyQuy(Luc.AddSeconds(2));
            Assert.Equal(ProjectStatus.PendingApproval, p.Status);
            Assert.True(p.WasEscrowed);

            p.Duyet(Luc.AddHours(1));
            Assert.Equal(ProjectStatus.Running, p.Status);
            Assert.Equal(Luc.AddHours(1), p.PublishedAt);
        }

        [Fact]
        public void Ledger_tu_choi_ky_quy_thi_ve_Nhap_kem_ly_do()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);

            p.KyQuyBiTuChoi("So du khong du", Luc);

            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.Equal("So du khong du", p.StatusReason);
            Assert.False(p.WasEscrowed);
        }

        [Fact]
        public void Khong_the_publish_hai_lan()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);

            RuleViolationException ex = Assert.Throws<RuleViolationException>(() => Publish(p, 100));
            Assert.Equal("chuyen_trang_thai_khong_hop_le", ex.Code);
        }

        [Fact]
        public void Khong_sua_duoc_cau_hinh_khi_da_roi_Nhap()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);

            Assert.Throws<RuleViolationException>(() => p.DatCauHinhGia(100000, 5, Luc.AddDays(1), Luc, QuyDinhMau.DuAn));
            Assert.Throws<RuleViolationException>(() => p.KiemTraCoTheNapDuLieu());
        }

        [Fact]
        public void Khong_cho_huy_du_an_khi_dang_gui_duyet_phai_dung_huy_gui_duyet()
        {
            LabelingProject choKyQuy = DuAnSanSang();
            Publish(choKyQuy, 100);
            Assert.Equal("dang_gui_duyet_dung_huy_gui_duyet", Assert.Throws<RuleViolationException>(() => choKyQuy.Huy("doi y", Luc)).Code);

            LabelingProject choDuyet = DuAnSanSang();
            Publish(choDuyet, 100);
            choDuyet.XacNhanDaKyQuy(Luc);
            Assert.Equal("dang_gui_duyet_dung_huy_gui_duyet", Assert.Throws<RuleViolationException>(() => choDuyet.Huy("doi y", Luc)).Code);
        }

        [Fact]
        public void Admin_tu_choi_thi_ve_Nhap_kem_ly_do_hoan_ky_quy_khong_dong_du_an()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            p.XacNhanDaKyQuy(Luc);
            Assert.Equal(1, p.SubmissionRound);

            p.TuChoiDuyet("  Câu hỏi chưa rõ nghĩa  ", Luc.AddHours(1));

            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.Equal("Câu hỏi chưa rõ nghĩa", p.StatusReason);
            Assert.Equal(VeNhapBoi.AdminTuChoi, p.ReturnedBy);
            Assert.False(p.WasEscrowed);
            Assert.Null(p.SubmittedForApprovalAt);
            Assert.Null(p.ClosedAt);
            Assert.False(p.DaKetThuc());

            // Nguoi thue sua duoc ngay (khong phai tao du an moi).
            p.CapNhatThongTin("Ten moi", "mo ta", ProjectVisibility.Public, Luc.AddHours(2), QuyDinhMau.DuAn);
            Assert.Equal("Ten moi", p.Name);
        }

        [Fact]
        public void Admin_tu_choi_bat_buoc_co_ly_do_va_chi_khi_cho_duyet()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            p.XacNhanDaKyQuy(Luc);

            Assert.Equal("thieu_ly_do", Assert.Throws<InvalidValueException>(() => p.TuChoiDuyet("   ", Luc)).Code);
            Assert.Equal(ProjectStatus.PendingApproval, p.Status);

            Assert.Throws<RuleViolationException>(() => DuAnSanSang().TuChoiDuyet("x", Luc));
            Assert.Throws<RuleViolationException>(() => DuAnDangChay().TuChoiDuyet("x", Luc));
        }

        [Fact]
        public void Nguoi_thue_huy_gui_duyet_luc_cho_duyet_thi_ve_Nhap_khong_ly_do()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            p.XacNhanDaKyQuy(Luc);

            p.RutGuiDuyet(Luc.AddHours(1));

            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.Null(p.StatusReason);
            Assert.Equal(VeNhapBoi.NguoiThueRut, p.ReturnedBy);
            Assert.False(p.WasEscrowed);
            Assert.Null(p.SubmittedForApprovalAt);
            Assert.False(p.DaKetThuc());
        }

        [Fact]
        public void Nguoi_thue_huy_gui_duyet_luc_cho_ky_quy_cung_duoc()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            Assert.Equal(ProjectStatus.PendingEscrow, p.Status);

            p.RutGuiDuyet(Luc);

            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.Equal(VeNhapBoi.NguoiThueRut, p.ReturnedBy);
            Assert.False(p.WasEscrowed);
        }

        [Fact]
        public void Huy_gui_duyet_chi_khi_cho_ky_quy_hoac_cho_duyet()
        {
            Assert.Throws<RuleViolationException>(() => DuAnSanSang().RutGuiDuyet(Luc));
            Assert.Throws<RuleViolationException>(() => DuAnDangChay().RutGuiDuyet(Luc));

            LabelingProject tamDung = DuAnDangChay();
            tamDung.TamDung(Luc);
            Assert.Throws<RuleViolationException>(() => tamDung.RutGuiDuyet(Luc));
        }

        [Fact]
        public void Publish_lai_tang_lan_gui_va_xoa_ly_do_tu_choi()
        {
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            Assert.Equal(1, p.SubmissionRound);
            p.XacNhanDaKyQuy(Luc);
            p.TuChoiDuyet("sai de", Luc);
            Assert.Equal("sai de", p.StatusReason);

            Publish(p, 100);
            Assert.Equal(2, p.SubmissionRound);
            Assert.Equal(ProjectStatus.PendingEscrow, p.Status);
            Assert.Null(p.StatusReason);
            Assert.Null(p.ReturnedBy);

            // Huy gui duyet roi gui lai: lan 3, van chay duoc toi Dang chay.
            p.XacNhanDaKyQuy(Luc);
            p.RutGuiDuyet(Luc);
            Publish(p, 100);
            Assert.Equal(3, p.SubmissionRound);
            p.XacNhanDaKyQuy(Luc);
            p.Duyet(Luc);
            Assert.Equal(ProjectStatus.Running, p.Status);
            Assert.Equal(3, p.SubmissionRound);
        }

        [Fact]
        public void Du_an_chua_tung_publish_co_lan_gui_0_va_ky_quy_bi_tu_choi_ghi_nguyen_nhan()
        {
            LabelingProject p = DuAnSanSang();
            Assert.Equal(0, p.SubmissionRound);

            Publish(p, 100);
            p.KyQuyBiTuChoi("So du khong du", Luc);

            Assert.Equal(VeNhapBoi.KyQuyBiTuChoi, p.ReturnedBy);
            Assert.Equal(1, p.SubmissionRound);
        }

        [Fact]
        public void Qua_72_gio_cho_duyet_thi_tu_ve_Nhap()
        {
            TimeSpan han = TimeSpan.FromHours(72);
            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            p.XacNhanDaKyQuy(Luc);

            Assert.False(p.DaQuaHanChoDuyet(han, Luc.AddHours(71)));
            Assert.Throws<RuleViolationException>(() => p.HuyDoQuaHanChoDuyet(han, Luc.AddHours(71)));

            p.HuyDoQuaHanChoDuyet(han, Luc.AddHours(72));
            Assert.Equal(ProjectStatus.Draft, p.Status);
            Assert.Equal(VeNhapBoi.QuaHanChoDuyet, p.ReturnedBy);
            Assert.Contains("về Nháp", p.StatusReason, StringComparison.Ordinal);
            Assert.False(p.WasEscrowed);
            Assert.Null(p.ClosedAt);

            // Sua roi gui lai duoc.
            Publish(p, 100);
            Assert.Equal(2, p.SubmissionRound);
        }

        [Fact]
        public void Dong_thu_bai_thi_Dang_cham_roi_Hoan_thanh_khi_chot()
        {
            LabelingProject p = DuAnDangChay();

            p.TamDung(Luc);
            Assert.Equal(ProjectStatus.Paused, p.Status);
            p.TiepTuc(Luc);

            // Hoan thanh chi den sau khi cham xong va chot, sau Dang cham.
            Assert.Throws<RuleViolationException>(() => p.HoanThanh(Luc));

            Assert.True(p.BatDauCham(Luc.AddDays(1)));
            Assert.Equal(ProjectStatus.Grading, p.Status);
            Assert.Equal(Luc.AddDays(1), p.GradingStartedAt);

            // Event giao lai: khong lam gi.
            Assert.False(p.BatDauCham(Luc.AddDays(1)));

            Assert.True(p.HoanThanh(Luc.AddDays(4)));
            Assert.Equal(ProjectStatus.Completed, p.Status);
            Assert.True(p.DaKetThuc());
            Assert.False(p.HoanThanh(Luc.AddDays(4)));

            Assert.Throws<RuleViolationException>(() => p.TamDung(Luc));
        }

        [Fact]
        public void Ket_thuc_som_chi_mot_lan_va_chi_khi_dang_chay_hoac_tam_dung()
        {
            LabelingProject nhap = DuAnSanSang();
            Assert.Throws<RuleViolationException>(() => nhap.YeuCauKetThucSom(Luc));

            LabelingProject p = DuAnDangChay();
            p.YeuCauKetThucSom(Luc);
            Assert.Equal(Luc, p.FinishRequestedAt);

            RuleViolationException lai = Assert.Throws<RuleViolationException>(() => p.YeuCauKetThucSom(Luc));
            Assert.Equal("da_yeu_cau_ket_thuc", lai.Code);
        }

        [Fact]
        public void Huy_du_an_dang_chay_phai_tam_dung_truoc()
        {
            LabelingProject p = DuAnDangChay();

            RuleViolationException loi = Assert.Throws<RuleViolationException>(() => p.Huy("doi y", Luc));
            Assert.Equal("can_tam_dung_truoc", loi.Code);

            p.TamDung(Luc);
            p.Huy("doi y", Luc);
            Assert.Equal(ProjectStatus.Cancelled, p.Status);
        }

        [Fact]
        public void Cau_hoi_vang_chi_sua_khi_Nhap_de_moi_bai_cham_cung_luat()
        {
            LabelingProject p = DuAnDangChay();
            p.TamDung(Luc);

            Assert.Throws<RuleViolationException>(() => p.KiemTraCoTheSuaCauHoiVang());
        }

        [Fact]
        public void Khong_tu_tham_gia_duoc_du_an_rieng_tu()
        {
            LabelingProject p = LabelingProject.Tao(Owner, "rieng", null, Modalities.Image, ProjectVisibility.Private, Luc, QuyDinhMau.DuAn);
            p.DatLabelSchema(PhanLoaiAnh("a", "b"), Luc);
            p.DatCauHinhGia(100000, 3, Luc.AddDays(1), Luc, QuyDinhMau.DuAn);
            Publish(p, 1);
            p.XacNhanDaKyQuy(Luc);
            p.Duyet(Luc);

            RuleViolationException ex = Assert.Throws<RuleViolationException>(() => p.KiemTraChoTuThamGia());
            Assert.Equal("du_an_rieng_tu", ex.Code);
        }

        [Fact]
        public void Phi_cong_them_duoc_chot_luc_publish_VD_M_15()
        {
            // 200.000d + 30% = 60.000d phi tren moi nguoi dat.
            Assert.Equal(60000, LabelingProject.TinhPhiVnd(200000, 30));

            LabelingProject p = DuAnSanSang();
            Publish(p, 100);
            Assert.Equal(Phi, p.PlatformFeePercent);
        }

        [Fact]
        public void Chi_phi_tran_so_thi_nem_loi_thay_vi_thanh_so_am()
        {
            LabelingProject p = DuAnMoi();
            p.DatCauHinhGia(long.MaxValue / 4, 50, Luc.AddDays(1), Luc, QuyDinhMau.DuAn);

            Assert.Throws<OverflowException>(() => p.ChiPhiUocTinhVnd(Phi));
        }

        [Fact]
        public void Con_cong_cu_chua_co_cau_hoi_thi_chua_publish_duoc()
        {
            LabelingProject p = DuAnSanSang();
            Assert.DoesNotContain("chua_co_cau_hoi", Thieu(p, 10, 0));

            // Luu nhap duoc khi con cong cu thieu cau hoi — chi chan publish.
            p.DatLabelSchema(
                LabelSchema.Doc("{\"modality\":\"image\",\"tools\":["
                    + "{\"name\":\"label\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"],\"question\":\"Anh nay la gi?\"},"
                    + "{\"name\":\"khung\",\"kind\":\"bbox\",\"classes\":[\"xe\"]}]}"),
                Luc);

            IReadOnlyList<string> thieu = Thieu(p, 10, 0);
            Assert.Contains("chua_co_cau_hoi", thieu);
            Assert.DoesNotContain("chua_co_tap_nhan", thieu);
            Assert.Equal("khung", Assert.Single(p.LabelSchema!.CongCuThieuCauHoi()));
        }

        [Fact]
        public void Cau_hoi_cong_cu_duoc_cat_khoang_trang_va_giu_trong_dang_chuan()
        {
            LabelSchema s = LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"],\"question\":\"  Con gi?  \"}]}");

            Assert.Equal("Con gi?", s.Tools[0].Question);
            Assert.Empty(s.CongCuThieuCauHoi());

            LabelSchema doc = LabelSchema.Doc(s.ToRawJson());
            Assert.Equal("Con gi?", doc.Tools[0].Question);
        }

        [Fact]
        public void Cau_hoi_cong_cu_toan_khoang_trang_coi_nhu_chua_dat()
        {
            LabelSchema s = LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"],\"question\":\"   \"}]}");

            Assert.Null(s.Tools[0].Question);
            Assert.Equal("label", Assert.Single(s.CongCuThieuCauHoi()));
            Assert.DoesNotContain("question", s.ToRawJson().Json);
        }

        [Fact]
        public void Tap_nhan_khong_con_cau_hoi_chung_va_dong_nhac()
        {
            // Cau hoi chung (label_schema.question) va dong nhac (tools[].hint) da bo (kien truc 3.35) — gui len la sai hinh dang.
            Assert.Throws<LabelFormatException>(() => LabelSchema.Doc(
                "{\"modality\":\"image\",\"question\":\"Con gi?\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"],\"question\":\"Con gi?\"}]}"));
            Assert.Throws<LabelFormatException>(() => LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"label\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"],\"question\":\"Con gi?\",\"hint\":\"chon mot\"}]}"));
        }
    }
}
