using System;
using System.Collections.Generic;
using Crowd.BuildingBlocks.Security;
using Crowd.Link.Api.Entities;
using Crowd.Link.Api.Exceptions;
using Crowd.Link.Api.Helpers;
using Crowd.Link.Api.Services;

namespace Crowd.Link.Tests
{
    public sealed class LinkRulesTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Chuan_hoa_link_dich_va_ten_mien()
        {
            UrlChuan u = UrlRules.ChuanHoa("  https://Sub.Example.COM/a?b=1  ");
            Assert.Equal("https://sub.example.com/a?b=1", u.Url);
            Assert.Equal("sub.example.com", u.TenMien);
        }

        [Theory]
        [InlineData("")]
        [InlineData("ftp://example.com/x")]
        [InlineData("example.com")]
        [InlineData("https://google.com@evil.com/")]
        [InlineData("http://localhost:8080/")]
        [InlineData("http://192.168.1.10/admin")]
        [InlineData("http://127.0.0.1/")]
        public void Tu_choi_link_dich_khong_hop_le(string url)
        {
            LinkException ex = Assert.Throws<LinkException>(() => UrlRules.ChuanHoa(url));
            Assert.Equal("url_khong_hop_le", ex.Code);
        }

        [Fact]
        public void Chan_ten_mien_chan_ca_ten_mien_con_nhung_khong_chan_ten_giong()
        {
            List<string> chan = new List<string> { "casino.com" };
            Assert.Equal("casino.com", UrlRules.TenMienBiChan("casino.com", chan));
            Assert.Equal("casino.com", UrlRules.TenMienBiChan("vip.casino.com", chan));
            Assert.Null(UrlRules.TenMienBiChan("notcasino.com", chan));

            Assert.Equal(new List<string> { "a.b.x.com", "b.x.com", "x.com", "com" }, UrlRules.CacTenMienCha("a.b.x.com"));
        }

        [Theory]
        [InlineData("casino.com", "casino.com")]
        [InlineData("  Casino.COM  ", "casino.com")]
        [InlineData("https://www.casino.com/abc?x=1", "casino.com")]
        [InlineData("http://casino.com", "casino.com")]
        [InlineData("HTTPS://WWW.Casino.com:8443/a/b#frag", "casino.com")]
        [InlineData("https://user:pass@casino.com/x", "casino.com")]
        [InlineData("https://user@www.casino.com:80", "casino.com")]
        [InlineData("casino.com/trang-chu?a=b", "casino.com")]
        [InlineData("casino.com?x=1", "casino.com")]
        [InlineData("casino.com#top", "casino.com")]
        [InlineData("casino.com.", "casino.com")]
        [InlineData("https://casino.com./x", "casino.com")]
        [InlineData("//www.casino.com/x", "casino.com")]
        [InlineData("*.casino.com", "casino.com")]
        [InlineData("www.casino.com", "casino.com")]
        [InlineData("vip.casino.com", "vip.casino.com")]
        [InlineData("https://vip.www.casino.com", "vip.www.casino.com")]
        [InlineData("www.com", "www.com")]
        [InlineData("localhost", "localhost")]
        [InlineData("http://192.168.1.10:8080/x", "192.168.1.10")]
        [InlineData("https://bücher.de/x", "xn--bcher-kva.de")]
        [InlineData("https://Dân-Chơi.vn/", "xn--dn-chi-wta64m.vn")]
        public void Tach_ten_mien_tu_o_admin_nhap(string nhap, string mong)
        {
            Assert.Equal(mong, UrlRules.TachTenMien(nhap));
            Assert.Equal(mong, UrlRules.ChuanHoaTenMienChan(nhap));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("https://")]
        [InlineData("https:///abc")]
        [InlineData("/abc")]
        [InlineData("?x=1")]
        [InlineData("casino com")]
        [InlineData("casino..com")]
        [InlineData("-casino.com")]
        [InlineData("casino-.com")]
        [InlineData("ca$ino.com")]
        [InlineData("casino.com,evil.com")]
        [InlineData("https://[::1]/x")]
        public void Tach_ten_mien_loi_tra_ve_400_tieng_viet(string? nhap)
        {
            Assert.Null(UrlRules.TachTenMien(nhap));
            LinkException ex = Assert.Throws<LinkException>(() => UrlRules.ChuanHoaTenMienChan(nhap));
            Assert.Equal(400, ex.Status);
            Assert.Equal("ten_mien_khong_hop_le", ex.Code);
            Assert.Contains("tên miền", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Tach_ten_mien_qua_dai_bi_tu_choi()
        {
            string nhan = new string('a', 63);
            string dai = nhan + "." + nhan + "." + nhan + "." + nhan + ".com"; // 63*4 + 3 + 4 = 259 > 253
            Assert.Null(UrlRules.TachTenMien(dai));
            Assert.Null(UrlRules.TachTenMien(new string('a', 64) + ".com"));
        }

        [Fact]
        public void Tach_ten_mien_hai_cach_nhap_cung_mot_ket_qua_de_chan_va_bo_chan_khop_nhau()
        {
            Assert.Equal(UrlRules.ChuanHoaTenMienChan("https://www.casino.com/a"), UrlRules.ChuanHoaTenMienChan("casino.com"));
        }

        [Fact]
        public void Alias_chi_gom_chu_so_gach()
        {
            UrlRules.KiemAlias("khuyen-mai_10");
            Assert.Throws<LinkException>(() => UrlRules.KiemAlias("ab"));
            Assert.Throws<LinkException>(() => UrlRules.KiemAlias("co dau cach"));
            Assert.Throws<LinkException>(() => UrlRules.KiemAlias("../admin"));
            Assert.Equal(9, UrlRules.SinhMa(9).Length);
        }

        [Fact]
        public void Ma_tra_cuu_cat_khoang_trang_va_giu_nguyen_hoa_thuong()
        {
            Assert.Equal("aB3xY9k", ModerationService.ChuanHoaMaTraCuu("  aB3xY9k "));
            Assert.Equal("khuyen-mai_10", ModerationService.ChuanHoaMaTraCuu("khuyen-mai_10"));
            Assert.NotEqual("ab3xy9k", ModerationService.ChuanHoaMaTraCuu("aB3xY9k"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Ma_tra_cuu_rong_thi_khong_co_link_nao_khop(string? code)
        {
            Assert.Null(ModerationService.ChuanHoaMaTraCuu(code));
        }

        [Fact]
        public void Ma_tra_cuu_dai_qua_cot_ma_thi_khong_co_link_nao_khop()
        {
            Assert.Null(ModerationService.ChuanHoaMaTraCuu(new string('a', ShortLink.CotMa + 1)));
            Assert.NotNull(ModerationService.ChuanHoaMaTraCuu(new string('a', ShortLink.CotMa)));
        }

        [Fact]
        public void Vo_hieu_hoa_theo_ma_chi_dung_cho_link_con_phuc_vu()
        {
            ShortLink l = ShortLink.Tao(Guid.NewGuid(), "abc1234", "https://x.com/", "x.com", null, null, null, null, Luc);
            l.KichHoat(Luc);

            Assert.True(l.VoHieuHoa("Admin: lua dao", Luc));
            Assert.Equal(LinkStatus.Disabled, l.Status);
            Assert.False(l.VoHieuHoa("Admin: lan hai", Luc));
        }

        [Fact]
        public void Link_cho_quet_moi_kich_hoat_hoac_chan_duoc()
        {
            ShortLink l = ShortLink.Tao(Guid.NewGuid(), "abc1234", "https://x.com/", "x.com", null, null, null, null, Luc);
            l.Chan("doc hai", Luc);
            Assert.Equal(LinkStatus.Blocked, l.Status);
            Assert.Throws<LinkException>(() => l.KichHoat(Luc));
            Assert.False(l.VoHieuHoa("x", Luc));

            Assert.Throws<LinkException>(() =>
                ShortLink.Tao(Guid.NewGuid(), "abc", "https://x.com/", "x.com", null, Luc.AddMinutes(-1), null, null, Luc));
        }

        [Fact]
        public void Mat_khau_link_bam_va_kiem()
        {
            string bam = MatKhauLink.Bam("bi-mat-123");
            Assert.StartsWith("pbkdf2-sha256$", bam);
            Assert.True(MatKhauLink.Kiem("bi-mat-123", bam));
            Assert.False(MatKhauLink.Kiem("bi-mat-124", bam));
            Assert.False(MatKhauLink.Kiem("bi-mat-123", "hong"));
            Assert.NotEqual(bam, MatKhauLink.Bam("bi-mat-123"));
        }

        [Fact]
        public void Bam_ip_co_muoi_va_doi_theo_ngay()
        {
            Assert.Equal(BamIp.Bam("1.2.3.4", "m"), BamIp.Bam("1.2.3.4", "m"));
            Assert.NotEqual(BamIp.Bam("1.2.3.4", "m"), BamIp.Bam("1.2.3.4", "khac"));
            Assert.NotEqual(BamIp.BamTheoNgay("1.2.3.4", "m", Luc), BamIp.BamTheoNgay("1.2.3.4", "m", Luc.AddDays(1)));
            Assert.Equal(BamIp.BamTheoNgay("1.2.3.4", "m", Luc), BamIp.BamTheoNgay("1.2.3.4", "m", Luc.AddHours(3)));
        }
    }
}
