using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Crowd.Identity.Api.Services;
using Microsoft.Extensions.Options;

namespace Crowd.Identity.Tests
{
    /// <summary>Ma nguoi xem (C24): 8 ky tu tat dinh tu id tai khoan, khong lo id, chuan hoa duoc khi admin go vao.</summary>
    public sealed class MaNguoiXemTests
    {
        private static readonly byte[] Khoa = new byte[32];

        private static KhoaDuLieu TaoKhoa(byte giaTri)
        {
            byte[] goc = new byte[32];
            for (int i = 0; i < goc.Length; i++)
            {
                goc[i] = giaTri;
            }

            return new KhoaDuLieu(Options.Create(new KhoaDuLieuOptions { Key = Convert.ToBase64String(goc) }));
        }

        [Fact]
        public void Cung_id_cung_khoa_thi_cung_ma_8_ky_tu_trong_bang_chu_cai()
        {
            Guid id = Guid.Parse("0192f3a4-7c1e-7a2b-9d10-5e6f7a8b9c0d");
            string a = MaNguoiXem.Tinh(Khoa, id, 0);
            string b = MaNguoiXem.Tinh(Khoa, id, 0);

            Assert.Equal(a, b);
            Assert.Equal(MaNguoiXem.DoDai, a.Length);
            foreach (char c in a)
            {
                Assert.Contains(c, MaNguoiXem.BangChuCai);
            }
        }

        [Fact]
        public void Bang_chu_cai_bo_ky_tu_de_nham_va_du_32_ky_tu()
        {
            Assert.Equal(32, MaNguoiXem.BangChuCai.Length);
            Assert.DoesNotContain('O', MaNguoiXem.BangChuCai);
            Assert.DoesNotContain('I', MaNguoiXem.BangChuCai);
            Assert.DoesNotContain('0', MaNguoiXem.BangChuCai);
            Assert.DoesNotContain('1', MaNguoiXem.BangChuCai);
        }

        [Fact]
        public void Khac_id_khac_khoa_khac_lan_thu_thi_ra_ma_khac()
        {
            Guid id = Guid.CreateVersion7();
            string goc = MaNguoiXem.Tinh(Khoa, id, 0);

            Assert.NotEqual(goc, MaNguoiXem.Tinh(Khoa, id, 1));
            Assert.NotEqual(goc, MaNguoiXem.Tinh(Khoa, Guid.CreateVersion7(), 0));
            byte[] khoaKhac = new byte[32];
            khoaKhac[0] = 1;
            Assert.NotEqual(goc, MaNguoiXem.Tinh(khoaKhac, id, 0));
        }

        [Fact]
        public void Phan_bo_deu_va_it_trung_tren_mot_nghin_tai_khoan()
        {
            // 1000 id → 2^40 ma: xac suat trung gan 0; neu hash bi lech (vd luon cung vai ky tu dau) test nay lo ra.
            HashSet<string> ma = new HashSet<string>(StringComparer.Ordinal);
            int[] dem = new int[32];
            for (int i = 0; i < 1000; i++)
            {
                string m = MaNguoiXem.Tinh(Khoa, Guid.CreateVersion7(), 0);
                ma.Add(m);
                dem[MaNguoiXem.BangChuCai.IndexOf(m[0], StringComparison.Ordinal)]++;
            }

            Assert.Equal(1000, ma.Count);
            foreach (int so in dem)
            {
                Assert.InRange(so, 5, 80);
            }
        }

        [Fact]
        public void Ma_khong_lo_id_va_khong_dung_chuoi_id()
        {
            Guid id = Guid.Parse("0192f3a4-7c1e-7a2b-9d10-5e6f7a8b9c0d");
            string ma = MaNguoiXem.Tinh(Khoa, id, 0);

            Assert.DoesNotContain(ma, id.ToString("N"), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void KhoaDuLieu_tach_khoa_con_nen_doi_khoa_goc_thi_doi_ma_nhung_khong_trung_voi_khoa_khac_muc_dich()
        {
            Guid id = Guid.CreateVersion7();
            KhoaDuLieu a = TaoKhoa(7);
            KhoaDuLieu a2 = TaoKhoa(7);
            KhoaDuLieu b = TaoKhoa(9);

            Assert.Equal(a.TinhMaNguoiXem(id, 0), a2.TinhMaNguoiXem(id, 0));
            Assert.NotEqual(a.TinhMaNguoiXem(id, 0), b.TinhMaNguoiXem(id, 0));
            Assert.Equal(MaNguoiXem.DoDai, a.TinhMaNguoiXem(id, 3).Length);
        }

        [Theory]
        [InlineData("k7qm2xpd", "K7QM2XPD")]
        [InlineData(" K7QM-2XPD ", "K7QM2XPD")]
        [InlineData("K7QM 2XPD", "K7QM2XPD")]
        [InlineData("K7QM2XP", null)]
        [InlineData("K7QM2XPDE", null)]
        [InlineData("K7QM2XP0", null)]
        [InlineData("K7QM2XPO", null)]
        [InlineData("K7QM2XP!", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void Chuan_hoa_ma_admin_go_vao(string? nhap, string? ra)
        {
            Assert.Equal(ra, MaNguoiXem.ChuanHoa(nhap));
        }

        [Fact]
        public void Ma_tinh_ra_luon_qua_duoc_chuan_hoa()
        {
            for (int i = 0; i < 200; i++)
            {
                string ma = MaNguoiXem.Tinh(Khoa, Guid.CreateVersion7(), i % 3);
                Assert.Equal(ma, MaNguoiXem.ChuanHoa(ma.ToLowerInvariant()));
            }
        }

        [Fact]
        public void Lan_thu_am_bi_tu_choi()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MaNguoiXem.Tinh(Khoa, Guid.NewGuid(), -1));
            Assert.Throws<ArgumentNullException>(() => MaNguoiXem.Tinh(null!, Guid.NewGuid(), 0));
        }
    }
}
