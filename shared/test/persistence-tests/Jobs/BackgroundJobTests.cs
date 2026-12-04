using System;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Xunit;

namespace Crowd.BuildingBlocks.Persistence.Tests.Jobs
{
    /// <summary>Vong doi mot viec nen trong bang jobs dung chung (kien truc 3.46).</summary>
    public sealed class BackgroundJobTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

        private sealed class ThamSo
        {
            public string Format { get; set; } = string.Empty;
        }

        private sealed class KetQua
        {
            public int SampleCount { get; set; }
        }

        private static BackgroundJob Moi()
        {
            return BackgroundJob.Tao("export", Guid.NewGuid(), "csv", new ThamSo { Format = "csv" }, Guid.NewGuid(), Luc);
        }

        [Fact]
        public void Viec_moi_o_hang_cho_va_tham_so_doc_lai_duoc()
        {
            BackgroundJob j = Moi();

            Assert.Equal(TrangThaiViec.ChoXuLy, j.State);
            Assert.True(j.DangCho());
            Assert.False(j.DaXong());
            Assert.Equal(0, j.Attempts);
            Assert.Equal("{\"format\":\"csv\"}", j.Payload);
            Assert.Equal("csv", j.DocThamSo<ThamSo>().Format);
            Assert.Null(j.DocKetQua<KetQua>());
        }

        [Fact]
        public void Thieu_loai_hoac_khoa_chong_trung_bi_tu_choi()
        {
            Assert.Throws<ArgumentException>(() => BackgroundJob.Tao(" ", Guid.NewGuid(), "a", new ThamSo(), null, Luc));
            Assert.Throws<ArgumentException>(() => BackgroundJob.Tao("export", Guid.NewGuid(), "", new ThamSo(), null, Luc));
            Assert.Throws<ArgumentException>(
                () => BackgroundJob.Tao("export", Guid.NewGuid(), new string('k', BackgroundJob.DoDaiKhoaToiDa + 1), new ThamSo(), null, Luc));
        }

        [Fact]
        public void Nhan_viec_roi_hoan_tat_ghi_ket_qua_va_han_dung()
        {
            BackgroundJob j = Moi();

            j.NhanViec(Luc);
            Assert.Equal(TrangThaiViec.DangXuLy, j.State);
            Assert.Equal(1, j.Attempts);
            Assert.True(j.DangCho());

            j.CapNhatTienDo(7);
            Assert.Equal(7, j.Progress);

            j.HoanTat(new KetQua { SampleCount = 12 }, Luc.AddSeconds(3), Luc.AddMinutes(10));

            Assert.Equal(TrangThaiViec.Xong, j.State);
            Assert.True(j.DaXong());
            Assert.Equal(12, j.DocKetQua<KetQua>()!.SampleCount);
            Assert.Equal(Luc.AddSeconds(3), j.FinishedAt);
            Assert.Equal(Luc.AddMinutes(10), j.ExpiresAt);
            Assert.Null(j.Error);
        }

        [Fact]
        public void Chua_nhan_thi_khong_chot_duoc_va_da_xong_thi_khong_nhan_lai()
        {
            BackgroundJob j = Moi();

            Assert.Throws<InvalidOperationException>(() => j.HoanTat(null, Luc));

            j.NhanViec(Luc);
            j.HoanTat(null, Luc);
            Assert.Throws<InvalidOperationException>(() => j.NhanViec(Luc));
        }

        [Fact]
        public void Tien_do_chi_ghi_khi_dang_chay()
        {
            BackgroundJob j = Moi();

            j.CapNhatTienDo(5);

            Assert.Equal(0, j.Progress);
        }

        [Fact]
        public void Loi_ky_thuat_con_luot_thi_ve_hang_cho_voi_han_thu_lai()
        {
            BackgroundJob j = Moi();
            j.NhanViec(Luc);
            j.CapNhatTienDo(4);

            j.ThuLaiSau("mat ket noi kho", Luc.AddSeconds(30));

            Assert.Equal(TrangThaiViec.ChoXuLy, j.State);
            Assert.Equal(Luc.AddSeconds(30), j.NextAttemptAt);
            Assert.Equal(0, j.Progress);
            Assert.Equal(1, j.Attempts);
            Assert.Equal("mat ket noi kho", j.Error);

            j.NhanViec(Luc.AddSeconds(31));
            Assert.Equal(2, j.Attempts);

            j.HoanTat(null, Luc.AddSeconds(40));
            Assert.Null(j.NextAttemptAt);
            Assert.Null(j.Error);
        }

        [Fact]
        public void Tra_lai_khi_tat_service_khong_tinh_lan_thu()
        {
            BackgroundJob j = Moi();
            j.NhanViec(Luc);

            j.TraLai();

            Assert.Equal(TrangThaiViec.ChoXuLy, j.State);
            Assert.Equal(0, j.Attempts);
        }

        [Fact]
        public void Loi_cat_ly_do_theo_do_dai_va_khong_ghi_de_khi_da_ket_thuc()
        {
            BackgroundJob j = Moi();
            j.NhanViec(Luc);

            j.Loi(new string('x', 5000), Luc.AddSeconds(1));
            Assert.Equal(TrangThaiViec.Loi, j.State);
            Assert.Equal(BackgroundJob.DoDaiLoiToiDa, j.Error!.Length);

            j.Loi("khac", Luc.AddSeconds(2));
            Assert.Equal(Luc.AddSeconds(1), j.FinishedAt);
            Assert.StartsWith("xxx", j.Error, StringComparison.Ordinal);
        }

        [Fact]
        public void Gian_cach_thu_lai_tang_gap_doi_toi_da_muoi_phut()
        {
            Assert.Equal(TimeSpan.FromSeconds(30), GianCachThuLai.Tinh(0));
            Assert.Equal(TimeSpan.FromSeconds(30), GianCachThuLai.Tinh(1));
            Assert.Equal(TimeSpan.FromMinutes(1), GianCachThuLai.Tinh(2));
            Assert.Equal(TimeSpan.FromMinutes(2), GianCachThuLai.Tinh(3));
            Assert.Equal(TimeSpan.FromMinutes(8), GianCachThuLai.Tinh(5));
            Assert.Equal(TimeSpan.FromMinutes(10), GianCachThuLai.Tinh(6));
            Assert.Equal(TimeSpan.FromMinutes(10), GianCachThuLai.Tinh(50));
        }
    }
}
