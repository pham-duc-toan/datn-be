using System;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Q13: nap mau gap loi ha tang (kho file / CSDL chap chon) → ve hang doi, thu lai gian dan; het luot moi bao loi.
    /// Truoc day kho file sap vai giay la mau hong luon, nguoi thue phai xoa va tai lai du file khong sao.
    /// </summary>
    public sealed class SampleThuLaiNapTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

        private static readonly TimeSpan Cho = TimeSpan.FromSeconds(30);

        private const string LyDo = "Hệ thống gặp sự cố khi xử lý file này — xoá mẫu rồi tải lại file.";

        private static Sample DangNap()
        {
            Guid duAn = Guid.NewGuid();
            Sample s = Sample.TaoChoNap(duAn, Modalities.Video, duAn + "/raw/a.mp4", "a.mp4", SampleMetadata.Rong, Luc, QuyDinhMau.DuLieu);
            s.BatDauNap();
            return s;
        }

        [Fact]
        public void Loi_ha_tang_lan_dau_ve_hang_doi_hen_30_giay()
        {
            Sample s = DangNap();

            bool conLuot = s.ThuLaiNap(Luc, 5, Cho, LyDo, 4000);

            Assert.True(conLuot);
            Assert.Equal(TrangThaiNap.ChoXuLy, s.IngestState);
            Assert.Equal(1, s.IngestAttempts);
            Assert.Equal(Luc.AddSeconds(30), s.IngestNextAt);
            Assert.Null(s.IngestError);
        }

        [Fact]
        public void Gian_dan_30_60_120_240_giay_roi_het_luot_thi_bao_loi()
        {
            Sample s = DangNap();
            DateTimeOffset bayGio = Luc;
            int[] choGiay = new int[] { 30, 60, 120, 240 };

            foreach (int giay in choGiay)
            {
                Assert.True(s.ThuLaiNap(bayGio, 5, Cho, LyDo, 4000));
                Assert.Equal(bayGio.AddSeconds(giay), s.IngestNextAt);
                bayGio = s.IngestNextAt!.Value;
                s.BatDauNap();
            }

            // Lan thu 5 van hong: het luot → mau loi voi cau de hieu, khong hen nua.
            Assert.False(s.ThuLaiNap(bayGio, 5, Cho, LyDo, 4000));
            Assert.Equal(TrangThaiNap.Loi, s.IngestState);
            Assert.Equal(LyDo, s.IngestError);
            Assert.Null(s.IngestNextAt);
            Assert.Equal(5, s.IngestAttempts);
        }

        [Fact]
        public void Cho_toi_da_gap_8_lan_moc_dau()
        {
            Sample s = DangNap();
            DateTimeOffset bayGio = Luc;
            for (int i = 0; i < 6; i++)
            {
                Assert.True(s.ThuLaiNap(bayGio, 10, Cho, LyDo, 4000));
                bayGio = s.IngestNextAt!.Value;
                s.BatDauNap();
            }

            Assert.True(s.ThuLaiNap(bayGio, 10, Cho, LyDo, 4000));
            Assert.Equal(bayGio.AddSeconds(240), s.IngestNextAt);
        }

        [Fact]
        public void Nap_xong_xoa_hen_thu_lai()
        {
            Sample s = DangNap();
            s.ThuLaiNap(Luc, 5, Cho, LyDo, 4000);
            s.BatDauNap();

            s.HoanTatNap("abc", 10, "video/mp4", SampleMetadata.Rong);

            Assert.Equal(TrangThaiNap.SanSang, s.IngestState);
            Assert.Null(s.IngestNextAt);
        }

        [Fact]
        public void Chi_mau_dang_xu_ly_moi_hen_thu_lai()
        {
            Guid duAn = Guid.NewGuid();
            Sample s = Sample.TaoChoNap(duAn, Modalities.Image, duAn + "/raw/a.png", "a.png", SampleMetadata.Rong, Luc, QuyDinhMau.DuLieu);

            Assert.Throws<RuleViolationException>(() => s.ThuLaiNap(Luc, 5, Cho, LyDo, 4000));
        }
    }
}
