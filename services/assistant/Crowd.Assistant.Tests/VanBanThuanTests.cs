using System;
using Crowd.Assistant.Api.Helpers;

namespace Crowd.Assistant.Tests
{
    /// <summary>Hau xu ly xac dinh: dua cau tra loi ve van ban thuan (FE chi hien dong "- " la gach dau dong, khong ve markdown).</summary>
    public sealed class VanBanThuanTests
    {
        [Theory]
        [InlineData("Có **4 dự án** chờ duyệt.", "Có 4 dự án chờ duyệt.")]
        [InlineData("Có __4 dự án__ chờ duyệt.", "Có 4 dự án chờ duyệt.")]
        [InlineData("# Tổng quan\nNội dung", "Tổng quan\nNội dung")]
        [InlineData("### Chi tiết\nNội dung", "Chi tiết\nNội dung")]
        [InlineData("Dòng một\n## Dòng hai", "Dòng một\nDòng hai")]
        public void Go_in_dam_va_tieu_de(string vao, string ra)
        {
            Assert.Equal(ra, VanBanThuan.ChuanHoa(vao));
        }

        [Theory]
        [InlineData("* Một\n* Hai", "- Một\n- Hai")]
        [InlineData("+ Một\n+ Hai", "- Một\n- Hai")]
        [InlineData("• Một\n• Hai", "- Một\n- Hai")]
        [InlineData("*   Một\n*   Hai", "- Một\n- Hai")]
        [InlineData("  * Một\n    * Hai", "- Một\n- Hai")]
        [InlineData("-   Một\n  - Hai", "- Một\n- Hai")]
        [InlineData("* **Làm bài**: 20.000 đồng", "- Làm bài: 20.000 đồng")]
        [InlineData("Danh sách:\r\n* Một\r\n* Hai", "Danh sách:\r\n- Một\r\n- Hai")]
        public void Doi_moi_kieu_gach_dau_dong_ve_gach_ngang(string vao, string ra)
        {
            Assert.Equal(ra, VanBanThuan.ChuanHoa(vao));
        }

        [Theory]
        [InlineData("1. Một\n2. Hai")]
        [InlineData("Số dư 50.000 đồng, tăng 5 * 2 lần so với -3 hôm trước.")]
        [InlineData("Tôi giúp bạn - nhanh thôi.")]
        [InlineData("")]
        public void Giu_nguyen_danh_sach_danh_so_va_dau_gach_hay_sao_giua_cau(string vao)
        {
            Assert.Equal(vao, VanBanThuan.ChuanHoa(vao));
        }
    }
}
