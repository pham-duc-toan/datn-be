using System;
using Crowd.Notification.Api.Consumers;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Tests
{
    /// <summary>
    /// ops.technical_alert (kien truc 3.74): ca du lieu hong / code loi → email doi ky thuat, MOT lan cho moi ca.
    /// </summary>
    public sealed class CanhBaoKyThuatTests
    {
        private static readonly DateTimeOffset BayGio = new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Cung_khoa_ca_thi_cung_ma_khac_khoa_thi_khac_ma()
        {
            Guid a = OpsTechnicalAlertProcessor.MaCa("ky_quy_con_tien:abc");
            Assert.Equal(a, OpsTechnicalAlertProcessor.MaCa("ky_quy_con_tien:abc"));
            Assert.NotEqual(a, OpsTechnicalAlertProcessor.MaCa("ky_quy_con_tien:abd"));
        }

        [Fact]
        public void Khoa_rong_la_loi()
        {
            Assert.Throws<ArgumentException>(() => OpsTechnicalAlertProcessor.MaCa(string.Empty));
        }

        [Fact]
        public void Email_mang_id_theo_ma_ca_de_chong_gui_trung_ben_vung()
        {
            Guid ma = OpsTechnicalAlertProcessor.MaCa("doi_soat_cong:chua_ghi_so:nap:123");
            EmailGiaoDich e = EmailGiaoDich.TaoVoiId(ma, Guid.Empty, "ops@x.vn", "Đội kỹ thuật", "tieu de", "noi dung", BayGio);

            Assert.Equal(ma, e.Id);
            Assert.Equal(EmailState.Pending, e.State);
            Assert.Equal("ops@x.vn", e.ToEmail);
        }

        [Fact]
        public void Noi_dung_email_neu_nguon_loai_ma_ca_va_noi_ro_khong_co_man_admin()
        {
            Guid duAn = Guid.CreateVersion7();
            NoiDung nd = NoiDungThongBao.EmailCanhBaoKyThuat("ledger-svc", "ky_quy_con_tien", "Dự án đã đóng nhưng ký quỹ còn tiền",
                "Ký quỹ còn 500.000 đ.", "ky_quy_con_tien:" + duAn.ToString("D"), duAn, null, 500000);

            Assert.Contains("Dự án đã đóng nhưng ký quỹ còn tiền", nd.TieuDe, StringComparison.Ordinal);
            Assert.Contains("ledger-svc", nd.NoiDungChinh, StringComparison.Ordinal);
            Assert.Contains("ky_quy_con_tien:" + duAn.ToString("D"), nd.NoiDungChinh, StringComparison.Ordinal);
            Assert.Contains("500.000 đ", nd.NoiDungChinh, StringComparison.Ordinal);
            Assert.Contains("MỘT email", nd.NoiDungChinh, StringComparison.Ordinal);
        }

        [Fact]
        public void Tieu_de_va_noi_dung_dai_bi_cat_cho_vua_cot()
        {
            NoiDung nd = NoiDungThongBao.EmailCanhBaoKyThuat("ledger-svc", "x", new string('t', 300), new string('m', 5000), "k", null, null, null);

            Assert.True(nd.TieuDe.Length <= 200);
            Assert.True(nd.NoiDungChinh.Length <= 4000);
        }
    }
}
