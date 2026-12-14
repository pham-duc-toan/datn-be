using System;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Han thue nap mau khi chay nhieu ban worker (kiem-nhieu-ban 5.3): ghi moc nhan, nhan lai khi qua han tinh mot luot,
    /// het luot thi bao loi (khong nhan mai), chot / loi / thu lai deu xoa moc.
    /// </summary>
    public sealed class SampleHanThueNapTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

        private const string LyDo = "Hệ thống gặp sự cố khi xử lý file này — xoá mẫu rồi tải lại file.";

        private static Sample ChoNap()
        {
            Guid duAn = Guid.NewGuid();
            return Sample.TaoChoNap(duAn, Modalities.Video, duAn + "/raw/a.mp4", "a.mp4", SampleMetadata.Rong, Luc, QuyDinhMau.DuLieu);
        }

        [Fact]
        public void Nhan_viec_ghi_moc_lam_tron_micro_giay()
        {
            Sample s = ChoNap();

            s.BatDauNap(Luc.AddTicks(7));

            Assert.Equal(TrangThaiNap.DangXuLy, s.IngestState);
            // Postgres luu micro giay: moc phai bang nhau sau khi doc lai thi ban chot moi nhan ra minh con giu quyen.
            Assert.Equal(Luc, s.IngestStartedAt);
        }

        [Fact]
        public void Nhan_lai_qua_han_dat_moc_moi_va_tinh_mot_luot()
        {
            Sample s = ChoNap();
            s.BatDauNap(Luc);

            bool tiep = s.NhanLaiQuaHan(Luc.AddMinutes(31), 5, LyDo, 4000);

            Assert.True(tiep);
            Assert.Equal(TrangThaiNap.DangXuLy, s.IngestState);
            Assert.Equal(Luc.AddMinutes(31), s.IngestStartedAt);
            Assert.Equal(1, s.IngestAttempts);
        }

        [Fact]
        public void Het_luot_nhan_lai_thi_mau_thanh_loi_va_khong_con_moc()
        {
            Sample s = ChoNap();
            s.BatDauNap(Luc);

            bool tiep = true;
            for (int i = 0; i < 5; i++)
            {
                tiep = s.NhanLaiQuaHan(Luc.AddMinutes(31 * (i + 1)), 5, LyDo, 4000);
            }

            Assert.False(tiep);
            Assert.Equal(TrangThaiNap.Loi, s.IngestState);
            Assert.Equal(LyDo, s.IngestError);
            Assert.Null(s.IngestStartedAt);
        }

        [Fact]
        public void Chot_thanh_cong_hoac_thu_lai_xoa_moc()
        {
            Sample xong = ChoNap();
            xong.BatDauNap(Luc);
            xong.HoanTatNap("ab", 10, "video/mp4", SampleMetadata.Rong);
            Assert.Null(xong.IngestStartedAt);

            Sample lai = ChoNap();
            lai.BatDauNap(Luc);
            Assert.True(lai.ThuLaiNap(Luc, 5, TimeSpan.FromSeconds(30), LyDo, 4000));
            Assert.Null(lai.IngestStartedAt);

            Sample hong = ChoNap();
            hong.BatDauNap(Luc);
            hong.NapLoi("hong", 4000);
            Assert.Null(hong.IngestStartedAt);
        }

        [Fact]
        public void Chi_mau_dang_xu_ly_moi_nhan_lai_duoc()
        {
            Sample s = ChoNap();
            Assert.Throws<RuleViolationException>(() => s.NhanLaiQuaHan(Luc, 5, LyDo, 4000));
        }
    }
}
