using System;
using System.Security.Cryptography;
using System.Text.Json;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Microsoft.Extensions.Options;
using Xunit;

namespace Crowd.BuildingBlocks.Tests.Storage
{
    /// <summary>
    /// Token xem truoc DUNG CHUNG phai TAT DINH theo (mau, khung ngay UTC): nhieu ban reco ra cung mot link → trinh duyet / CDN
    /// dung chung cache. Nonce AES-GCM = HMAC(khoa con, toan bo ban ro) cat 12 byte (synthetic IV): khong bao gio dung lai nonce
    /// cho hai ban ro khac nhau. Luong xem ca nhan (TaoLink) van nonce ngau nhien.
    /// </summary>
    public sealed class TokenXemTruocTatDinhTests
    {
        private const string KhoaB64 = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

        // Tinh doc lap bang Python (HKDF-SHA256 + HMAC-SHA256 + AES-GCM cua thu vien cryptography) — xem services/media/tests/test_grant.py.
        private const string TokenTatDinhVector =
            "rZmDBBHQ9BAh1oIQ1HzUzozKSMnLNuwzf4OIq6uewt8QTx7PCMMeAxaaiv0SZ9Fe-R8j5PenK4I12kT4SNPDkDtdN5LcNwrCgkHnZ1EiwZj9BATaGY6R6-nZMPtH-9vGRuuo70C9KkBYwE10U5O5mN3gURFxdgUaPAHqWw83OdEreeS3HwWkz-hVClZSKED7xBXjPait9ur8lrCnBRNT_6GAkJxX04h6EjeQW_XNpJwB1zQz0rgD6PPk0ADFxkoX5pE2gHapuk8bs7ggmrrbapr7aS9W_2PPLxmNesHQ1mtuxsr-0Xgr46QeKKZk93ZJWOxzg9VUcFW1wVRsJXSVDBUv-T26pNNcWHpHYBLRWm7cgCoA";

        private sealed class DongHo : TimeProvider
        {
            private readonly DateTimeOffset _luc;

            public DongHo(DateTimeOffset luc)
            {
                _luc = luc;
            }

            public override DateTimeOffset GetUtcNow()
            {
                return _luc;
            }
        }

        private sealed class SettingThoiGian : ISettings
        {
            public bool DungSai(string key)
            {
                return false;
            }

            public int SoNguyen(string key)
            {
                return 0;
            }

            public long SoLon(string key)
            {
                return 0;
            }

            public double SoThuc(string key)
            {
                return 0;
            }

            public TimeSpan ThoiGian(string key)
            {
                return TimeSpan.FromMinutes(5);
            }

            public string Chuoi(string key)
            {
                return string.Empty;
            }
        }

        private static MediaLinks TaoBan(DateTimeOffset luc, string khoaB64)
        {
            MediaLinksOptions o = new MediaLinksOptions { PublicUrl = "http://gw", GrantKey = khoaB64 };
            return new MediaLinks(Options.Create(o), new SettingThoiGian(), new DongHo(luc));
        }

        private static MauCanXem Mau(Guid sampleId)
        {
            return new MauCanXem
            {
                SampleId = sampleId,
                ProjectId = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                StorageKey = "projects/abc/x.png",
                Modality = "image",
            };
        }

        private static string Token(string link)
        {
            int i = link.LastIndexOf('/');
            return link.Substring(i + 1);
        }

        private static string NonceHex(string token)
        {
            string b64 = token.Replace('-', '+').Replace('_', '/');
            b64 = b64 + new string('=', (4 - (b64.Length % 4)) % 4);
            byte[] tatCa = Convert.FromBase64String(b64);
            byte[] nonce = new byte[MediaGrant.DoDaiNonce];
            Buffer.BlockCopy(tatCa, 0, nonce, 0, MediaGrant.DoDaiNonce);
            return Convert.ToHexString(nonce);
        }

        private static readonly DateTimeOffset Sang = new DateTimeOffset(2026, 12, 14, 8, 15, 0, TimeSpan.Zero);

        [Fact]
        public void Ra_dung_vector_tinh_doc_lap_bang_Python()
        {
            byte[] khoa = MediaGrant.DocKhoa(KhoaB64);
            Guid mau = Guid.Parse("22222222-2222-2222-2222-222222222222");
            DateTimeOffset dau = DateTimeOffset.FromUnixTimeSeconds(1760000000);
            byte[] noiDung = MediaGrant.TaoNoiDung(Mau(mau), NguoiXem.XemTruoc(), MediaGrant.GrantIdXemTruoc(khoa, mau, dau), dau, dau.AddDays(2), true);

            Assert.Equal(TokenTatDinhVector, MediaGrant.MaHoaTatDinh(khoa, noiDung));
            Assert.Equal("ad99830411d0f41021d68210", NonceHex(TokenTatDinhVector).ToLowerInvariant());
        }

        [Fact]
        public void Hai_ban_reco_cung_mau_cung_ngay_ra_cung_link()
        {
            MauCanXem mau = Mau(Guid.NewGuid());
            string a = TaoBan(Sang, KhoaB64).TaoLinkXemTruoc(mau)!;
            string b = TaoBan(Sang.AddHours(7).AddMinutes(13), KhoaB64).TaoLinkXemTruoc(mau)!;
            Assert.Equal(a, b);
            Assert.StartsWith("http://gw/media/xt/", a, StringComparison.Ordinal);
        }

        [Fact]
        public void Goi_nhieu_lan_tren_mot_ban_van_cung_link()
        {
            MediaLinks ban = TaoBan(Sang, KhoaB64);
            MauCanXem mau = Mau(Guid.NewGuid());
            Assert.Equal(ban.TaoLinkXemTruoc(mau), ban.TaoLinkXemTruoc(mau));
        }

        [Fact]
        public void Khac_mau_thi_khac_token_va_khac_nonce()
        {
            MediaLinks ban = TaoBan(Sang, KhoaB64);
            string a = Token(ban.TaoLinkXemTruoc(Mau(Guid.NewGuid()))!);
            string b = Token(ban.TaoLinkXemTruoc(Mau(Guid.NewGuid()))!);
            Assert.NotEqual(a, b);
            Assert.NotEqual(NonceHex(a), NonceHex(b));
        }

        [Fact]
        public void Khac_ngay_thi_khac_token_va_khac_nonce()
        {
            MauCanXem mau = Mau(Guid.NewGuid());
            string homNay = Token(TaoBan(Sang, KhoaB64).TaoLinkXemTruoc(mau)!);
            string ngayMai = Token(TaoBan(Sang.AddDays(1), KhoaB64).TaoLinkXemTruoc(mau)!);
            Assert.NotEqual(homNay, ngayMai);
            Assert.NotEqual(NonceHex(homNay), NonceHex(ngayMai));
        }

        [Fact]
        public void Khac_khoa_thi_khac_token()
        {
            MauCanXem mau = Mau(Guid.NewGuid());
            string khoaKhac = Convert.ToBase64String(new byte[32]);
            Assert.NotEqual(TaoBan(Sang, KhoaB64).TaoLinkXemTruoc(mau), TaoBan(Sang, khoaKhac).TaoLinkXemTruoc(mau));
        }

        [Fact]
        public void Giai_ma_duoc_va_dung_noi_dung_xem_truoc()
        {
            Guid sampleId = Guid.NewGuid();
            string token = Token(TaoBan(Sang, KhoaB64).TaoLinkXemTruoc(Mau(sampleId))!);
            byte[] noiDung = MediaGrant.GiaiMa(MediaGrant.DocKhoa(KhoaB64), token);

            using (JsonDocument doc = JsonDocument.Parse(noiDung))
            {
                JsonElement g = doc.RootElement;
                Assert.Equal(sampleId, g.GetProperty("s").GetGuid());
                Assert.Equal("projects/abc/x.png", g.GetProperty("k").GetString());
                Assert.Equal(1, g.GetProperty("xt").GetInt32());
                Assert.Equal("preview", g.GetProperty("r").GetString());
                Assert.Equal(JsonValueKind.Null, g.GetProperty("u").ValueKind);
                DateTimeOffset dauNgay = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
                Assert.Equal(dauNgay.ToUnixTimeSeconds(), g.GetProperty("iat").GetInt64());
                Assert.Equal(dauNgay.AddDays(2).ToUnixTimeSeconds(), g.GetProperty("exp").GetInt64());
            }
        }

        [Fact]
        public void Nonce_la_HMAC_cua_toan_bo_ban_ro_nen_doi_mot_byte_la_doi_nonce()
        {
            byte[] khoa = MediaGrant.DocKhoa(KhoaB64);
            byte[] a = new byte[] { 1, 2, 3, 4, 5 };
            byte[] b = new byte[] { 1, 2, 3, 4, 6 };
            Assert.Equal(MediaGrant.NonceTatDinh(khoa, a), MediaGrant.NonceTatDinh(khoa, a));
            Assert.NotEqual(MediaGrant.NonceTatDinh(khoa, a), MediaGrant.NonceTatDinh(khoa, b));
            Assert.Equal(MediaGrant.DoDaiNonce, MediaGrant.NonceTatDinh(khoa, a).Length);
        }

        [Fact]
        public void Khoa_con_khac_khoa_token()
        {
            byte[] khoa = MediaGrant.DocKhoa(KhoaB64);
            Assert.NotEqual(khoa, MediaGrant.KhoaConTatDinh(khoa));
            Assert.Equal(32, MediaGrant.KhoaConTatDinh(khoa).Length);
        }

        [Fact]
        public void Luong_xem_ca_nhan_van_dung_nonce_ngau_nhien()
        {
            MediaLinks ban = TaoBan(Sang, KhoaB64);
            MauCanXem mau = Mau(Guid.NewGuid());
            NguoiXem nguoi = NguoiXem.Labeler(Guid.NewGuid());
            string a = Token(ban.TaoLink(mau, nguoi));
            string b = Token(ban.TaoLink(mau, nguoi));
            Assert.NotEqual(a, b);
            Assert.NotEqual(NonceHex(a), NonceHex(b));
        }

        [Fact]
        public void Mau_khong_phai_anh_video_am_thanh_thi_khong_co_link()
        {
            MauCanXem van = new MauCanXem
            {
                SampleId = Guid.NewGuid(),
                ProjectId = Guid.NewGuid(),
                StorageKey = "k",
                Modality = "text",
            };
            Assert.Null(TaoBan(Sang, KhoaB64).TaoLinkXemTruoc(van));
        }
    }
}
