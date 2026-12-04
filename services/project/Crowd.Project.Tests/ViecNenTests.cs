using System;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.Labeling;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Viec nen cua doanh nghiep (kien truc 3.41 / 3.46): giai nen ZIP anh va tao file ket qua — moi viec mot dong trong
    /// bang jobs dung chung; phan rieng tung loai nam o payload / result.
    /// </summary>
    public sealed class ViecZipTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

        private static BackgroundJob Phieu(Guid duAn)
        {
            return ViecZip.Tao(duAn, ViecZip.TienToKhoa(duAn) + Guid.NewGuid() + ".zip", "anh.zip", 1024, Guid.NewGuid(), Luc, QuyDinhMau.DuLieu);
        }

        [Fact]
        public void Phieu_moi_o_hang_cho_khoa_chong_trung_la_khoa_file()
        {
            Guid duAn = Guid.NewGuid();
            BackgroundJob z = Phieu(duAn);
            ThamSoZip thamSo = z.DocThamSo<ThamSoZip>();

            Assert.Equal(ViecZip.Loai, z.Kind);
            Assert.Equal(TrangThaiViec.ChoXuLy, z.State);
            Assert.Equal(duAn, z.ProjectId);
            Assert.Equal(thamSo.StorageKey, z.DedupeKey);
            Assert.Equal("anh.zip", thamSo.OriginalName);
            Assert.Equal(1024, thamSo.SizeBytes);
        }

        [Fact]
        public void Khoa_cua_du_an_khac_hoac_khong_phai_zip_bi_tu_choi()
        {
            Guid duAn = Guid.NewGuid();
            Guid khac = Guid.NewGuid();

            Assert.Equal("khoa_zip_khong_hop_le", Assert.Throws<InvalidValueException>(
                () => ViecZip.Tao(duAn, ViecZip.TienToKhoa(khac) + "a.zip", "a.zip", 10, null, Luc, QuyDinhMau.DuLieu)).Code);
            Assert.Equal("khoa_zip_khong_hop_le", Assert.Throws<InvalidValueException>(
                () => ViecZip.Tao(duAn, duAn + "/raw/a.png", "a.png", 10, null, Luc, QuyDinhMau.DuLieu)).Code);
            Assert.Equal("khoa_zip_khong_hop_le", Assert.Throws<InvalidValueException>(
                () => ViecZip.Tao(duAn, ViecZip.TienToKhoa(duAn) + "../x.zip", "x.zip", 10, null, Luc, QuyDinhMau.DuLieu)).Code);
            Assert.Equal("zip_rong", Assert.Throws<InvalidValueException>(
                () => ViecZip.Tao(duAn, ViecZip.TienToKhoa(duAn) + "a.zip", "a.zip", 0, null, Luc, QuyDinhMau.DuLieu)).Code);
        }

        [Fact]
        public void Ten_trong_thi_dat_ten_mac_dinh()
        {
            Guid duAn = Guid.NewGuid();
            BackgroundJob z = ViecZip.Tao(duAn, ViecZip.TienToKhoa(duAn) + "a.zip", "  ", 10, null, Luc, QuyDinhMau.DuLieu);

            Assert.Equal("anh.zip", z.DocThamSo<ThamSoZip>().OriginalName);
        }

        [Fact]
        public void Giai_nen_xong_ghi_so_anh_va_so_bo_qua_vao_ket_qua()
        {
            BackgroundJob z = Phieu(Guid.NewGuid());
            z.NhanViec(Luc);

            z.HoanTat(new KetQuaZip { ImageCount = 12, SkippedCount = 3 }, Luc.AddMinutes(1));

            KetQuaZip kq = z.DocKetQua<KetQuaZip>()!;
            Assert.Equal(TrangThaiViec.Xong, z.State);
            Assert.Equal(12, kq.ImageCount);
            Assert.Equal(3, kq.SkippedCount);
        }

        [Fact]
        public void Ma_mau_cua_anh_co_dinh_theo_phieu_va_vi_tri()
        {
            Guid phieu = Guid.NewGuid();
            Guid khac = Guid.NewGuid();

            // Lam lai phieu (thu lai sau loi, worker chet giua chung) cho dung ma cu → anh ghi de dung khoa cu.
            Assert.Equal(ViecZip.MaMauCuaAnh(phieu, 0), ViecZip.MaMauCuaAnh(phieu, 0));
            Assert.NotEqual(ViecZip.MaMauCuaAnh(phieu, 0), ViecZip.MaMauCuaAnh(phieu, 1));
            Assert.NotEqual(ViecZip.MaMauCuaAnh(phieu, 0), ViecZip.MaMauCuaAnh(khac, 0));
            Assert.Equal(8, ViecZip.MaMauCuaAnh(phieu, 7).Version);
            Assert.Throws<ArgumentOutOfRangeException>(() => ViecZip.MaMauCuaAnh(phieu, -1));
        }

        [Fact]
        public void Anh_trong_zip_dung_ma_cho_truoc_lam_khoa_file()
        {
            Guid duAn = Guid.NewGuid();
            BackgroundJob z = Phieu(duAn);
            Guid ma = ViecZip.MaMauCuaAnh(z.Id, 3);

            Sample s = Sample.TaoAnhTrongZip(ma, duAn, "a.png", "image/png", ".png", 5, "abc", SampleMetadata.Rong, Luc, QuyDinhMau.DuLieu);

            Assert.Equal(ma, s.Id);
            Assert.Equal(duAn + "/" + ma + ".png", s.StorageKey);
            Assert.Equal(TrangThaiNap.SanSang, s.IngestState);
        }
    }

    public sealed class ViecXuatTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Lan_tao_moi_o_hang_cho_khoa_chong_trung_la_dinh_dang()
        {
            BackgroundJob j = ViecXuat.Tao(Guid.NewGuid(), "yolo", Guid.NewGuid(), Luc);

            Assert.Equal(ViecXuat.Loai, j.Kind);
            Assert.Equal(TrangThaiViec.ChoXuLy, j.State);
            Assert.Equal("yolo", ViecXuat.DinhDang(j));
            Assert.Equal("yolo", j.DocThamSo<ThamSoXuat>().Format);
            Assert.Null(j.DocKetQua<KetQuaXuat>());
        }

        [Fact]
        public void Khoa_file_moi_nam_trong_thu_muc_du_an()
        {
            Guid duAn = Guid.NewGuid();
            BackgroundJob j = ViecXuat.Tao(duAn, "yolo", null, Luc);

            Assert.Equal(duAn + "/exports/" + j.Id + ".yolo.zip", ViecXuat.KhoaFileMoi(j, ".yolo.zip"));
        }

        [Fact]
        public void Tao_xong_ghi_file_va_dau_van_tay_vao_ket_qua()
        {
            BackgroundJob j = ViecXuat.Tao(Guid.NewGuid(), "csv", null, Luc);
            j.NhanViec(Luc);

            j.HoanTat(
                new KetQuaXuat
                {
                    StorageKey = ViecXuat.KhoaFileMoi(j, ".csv"),
                    FileName = "ket-qua.csv",
                    ContentType = "text/csv",
                    SizeBytes = 2048,
                    Fingerprint = "abc",
                    SampleCount = 7,
                },
                Luc.AddSeconds(3));

            KetQuaXuat kq = j.DocKetQua<KetQuaXuat>()!;
            Assert.Equal(2048, kq.SizeBytes);
            Assert.Equal(7, kq.SampleCount);
            Assert.Equal("abc", kq.Fingerprint);
            Assert.EndsWith("/exports/" + j.Id + ".csv", kq.StorageKey, StringComparison.Ordinal);
        }

        [Fact]
        public void Thieu_dinh_dang_bi_tu_choi()
        {
            Assert.Throws<ArgumentException>(() => ViecXuat.Tao(Guid.NewGuid(), " ", null, Luc));
        }
    }

    public sealed class XuatKetQuaTests
    {
        private static readonly LabelSchema VanBan = LabelSchema.Doc(
            "{\"modality\":\"text\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"]}]}");

        private static readonly LabelSchema AnhKhung = LabelSchema.Doc(
            "{\"modality\":\"image\",\"tools\":[{\"name\":\"vat\",\"kind\":\"bbox\",\"classes\":[\"xe\",\"nguoi\"]}]}");

        [Fact]
        public void Dinh_dang_chuan_hoa_chu_thuong_bo_trong_la_json()
        {
            Assert.Equal("json", XuatKetQua.ChuanHoa(null));
            Assert.Equal("json", XuatKetQua.ChuanHoa("  "));
            Assert.Equal("yolo-seg", XuatKetQua.ChuanHoa(" YOLO-Seg "));
            Assert.Equal("dinh_dang_chua_ho_tro", Assert.Throws<InvalidValueException>(() => XuatKetQua.ChuanHoa("xml")).Code);
        }

        [Fact]
        public void Dinh_dang_khong_hop_du_an_bi_tu_choi_ngay_luc_yeu_cau()
        {
            Assert.Equal("coco_chi_cho_khung_anh", Assert.Throws<InvalidValueException>(() => XuatKetQua.KiemHopDuAn(VanBan, "coco")).Code);
            Assert.Equal("khung_chi_cho_anh", Assert.Throws<InvalidValueException>(() => XuatKetQua.KiemHopDuAn(VanBan, "yolo")).Code);
            Assert.Equal("dinh_dang_khong_hop_du_an", Assert.Throws<InvalidValueException>(() => XuatKetQua.KiemHopDuAn(AnhKhung, "conll")).Code);
        }

        [Fact]
        public void Dinh_dang_hop_du_an_qua_kiem()
        {
            XuatKetQua.KiemHopDuAn(VanBan, "json");
            XuatKetQua.KiemHopDuAn(VanBan, "csv");
            XuatKetQua.KiemHopDuAn(AnhKhung, "coco");
            XuatKetQua.KiemHopDuAn(AnhKhung, "yolo");
            XuatKetQua.KiemHopDuAn(AnhKhung, "voc");
        }

        [Fact]
        public void Duoi_file_lay_tu_ten_goi_y()
        {
            Guid duAn = Guid.NewGuid();

            Assert.Equal(".yolo.zip", XuatKetQua.Duoi("ket-qua-" + duAn + ".yolo.zip", duAn));
            Assert.Equal(".csv", XuatKetQua.Duoi("ket-qua-" + duAn + ".csv", duAn));
        }
    }
}
