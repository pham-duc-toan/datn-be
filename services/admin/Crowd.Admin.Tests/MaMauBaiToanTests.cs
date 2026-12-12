using System.Collections.Generic;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Services;

namespace Crowd.Admin.Tests
{
    /// <summary>Sinh ma mau bai toan tu ten (C11): bo dau, gach noi, chong trung, ma du phong.</summary>
    public sealed class MaMauBaiToanTests
    {
        [Theory]
        [InlineData("Phân loại cảm xúc", "phan-loai-cam-xuc")]
        [InlineData("  Đánh dấu  ĐỊA ĐIỂM!!  ", "danh-dau-dia-diem")]
        [InlineData("NER tiếng Việt (v2)", "ner-tieng-viet-v2")]
        [InlineData("Phát hiện vật thể — khung xoay", "phat-hien-vat-the-khung-xoay")]
        [InlineData("a___b---c", "a-b-c")]
        [InlineData("---Mẫu 1---", "mau-1")]
        [InlineData("OCR/Chữ viết tay", "ocr-chu-viet-tay")]
        [InlineData("日本語 text", "text")]
        public void Goc_tu_ten_bo_dau_va_gach_noi(string ten, string mong)
        {
            Assert.Equal(mong, MaMauBaiToan.GocTuTen(ten));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("!!!???")]
        [InlineData("--- --- ---")]
        [InlineData("日本語")]
        public void Ten_khong_con_chu_so_thi_goc_rong(string? ten)
        {
            Assert.Equal(string.Empty, MaMauBaiToan.GocTuTen(ten));
        }

        [Fact]
        public void Goc_cat_theo_do_dai_va_con_cho_cho_hau_to()
        {
            string ten = new string('a', 30) + " " + new string('b', 40);
            string goc = MaMauBaiToan.GocTuTen(ten);
            Assert.True(goc.Length <= 50);
            Assert.False(goc.EndsWith('-'));
            // Cot ma 60 ky tu: goc + "-99999" van vua.
            Assert.True(MaMauBaiToan.UngVien(goc, 99999).Length <= MauBaiToan.DoDaiMaToiDa);
        }

        [Fact]
        public void Ma_du_phong_co_tien_to_mau_va_chuoi_ngan_hop_le()
        {
            string a = MaMauBaiToan.DuPhong();
            string b = MaMauBaiToan.DuPhong();
            Assert.StartsWith("mau-", a);
            Assert.Equal(10, a.Length);
            Assert.Matches("^mau-[a-z0-9]{6}$", a);
            Assert.NotEqual(a, b);
        }

        [Fact]
        public void Ung_vien_dau_la_ma_goc_tiep_theo_them_hau_to_tu_2()
        {
            Assert.Equal("phan-loai-cam-xuc", MaMauBaiToan.UngVien("phan-loai-cam-xuc", 1));
            Assert.Equal("phan-loai-cam-xuc-2", MaMauBaiToan.UngVien("phan-loai-cam-xuc", 2));
            Assert.Equal("phan-loai-cam-xuc-13", MaMauBaiToan.UngVien("phan-loai-cam-xuc", 13));
            Assert.Equal(
                new List<string> { "x", "x-2", "x-3" },
                MaMauBaiToan.DanhSachUngVien("x", 1, 3));
            Assert.Equal(
                new List<string> { "x-4", "x-5" },
                MaMauBaiToan.DanhSachUngVien("x", 4, 2));
        }

        [Fact]
        public void Trung_thi_them_hau_to_2_roi_3()
        {
            HashSet<string> daDung = new HashSet<string>();
            Assert.Equal(1, MaMauBaiToan.ThuTuConTrong("mau-a", 1, 20, daDung));

            daDung.Add("mau-a");
            Assert.Equal(2, MaMauBaiToan.ThuTuConTrong("mau-a", 1, 20, daDung));

            daDung.Add("mau-a-2");
            Assert.Equal(3, MaMauBaiToan.ThuTuConTrong("mau-a", 1, 20, daDung));
        }

        [Fact]
        public void Thu_tu_con_trong_bo_qua_khe_da_dung_va_tra_ve_khe_dau_tien()
        {
            // Da dung: goc, -2, -4 → -3 con trong (mau da bi xoa / sua tay), khong nhay thang len -5.
            HashSet<string> daDung = new HashSet<string> { "x", "x-2", "x-4" };
            Assert.Equal(3, MaMauBaiToan.ThuTuConTrong("x", 1, 20, daDung));
        }

        [Fact]
        public void Het_cho_trong_trong_lo_thi_tra_ve_am_de_chuyen_lo_sau()
        {
            HashSet<string> daDung = new HashSet<string>(MaMauBaiToan.DanhSachUngVien("x", 1, 20));
            Assert.Equal(-1, MaMauBaiToan.ThuTuConTrong("x", 1, 20, daDung));
            Assert.Equal(21, MaMauBaiToan.ThuTuConTrong("x", 21, 20, daDung));
        }
    }
}
