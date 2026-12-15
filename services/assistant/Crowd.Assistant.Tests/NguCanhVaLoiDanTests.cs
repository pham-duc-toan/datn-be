using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Services;

namespace Crowd.Assistant.Tests
{
    /// <summary>Buoc 5 cua luong hoi dap: trang nguoi dung dang mo → ngu canh (trang, tab, bo loc, doi tuong).</summary>
    public sealed class NguCanhTrangTests
    {
        private static readonly Guid DuAn = new Guid("11111111-2222-3333-4444-555555555555");

        private static Task<NguCanhTrang> DungAsync(string role, string page, DichVuGia dv, string? auth = "Bearer tk")
        {
            return MoiTruongTroLy.DungNguCanh(dv).DungAsync(role, MoiTruongTroLy.Vai(role), page, auth, CancellationToken.None);
        }

        [Fact]
        public async Task Trang_du_an_lay_them_ten_trang_thai_thuong_bang_token_nguoi_dung()
        {
            string json = "{\"id\":\"" + DuAn + "\",\"name\":\"Phân loại ảnh mèo\",\"status\":\"published\",\"rewardVnd\":30000,\"slots\":10,\"questionCount\":12,\"deadline\":\"2027-01-01T00:00:00Z\",\"ownerEmail\":\"chu@crowd.local\"}";
            DichVuGia dv = new DichVuGia().Tra("/projects/" + DuAn, json);

            NguCanhTrang nc = await DungAsync("business", "/du-an/" + DuAn + "?tab=thanh-vien", dv, "Bearer tk-that");

            Assert.Equal("chi_tiet_du_an", nc.Trang!.Ma);
            Assert.Equal(DuAn, nc.DuAnId);
            Assert.Equal("Phân loại ảnh mèo", nc.TenDuAn);
            Assert.Equal("thanh-vien", nc.Tab);
            Assert.NotNull(nc.TabNoiDung);
            string doiTuong = string.Join(" | ", nc.DoiTuong);
            Assert.Contains("Phân loại ảnh mèo", doiTuong, StringComparison.Ordinal);
            Assert.Contains("30.000 đồng", doiTuong, StringComparison.Ordinal);
            Assert.DoesNotContain("chu@crowd.local", doiTuong, StringComparison.Ordinal);
            Assert.Equal("Bearer tk-that", dv.Authorization[0]);
            Assert.Equal("/projects/" + DuAn, dv.DuongDan[0]);
        }

        [Theory]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(500)]
        public async Task Khong_xem_duoc_doi_tuong_thi_bo_qua_khong_bao_loi(int status)
        {
            DichVuGia dv = new DichVuGia().TraLoi("/projects/", status);
            NguCanhTrang nc = await DungAsync("business", "/du-an/" + DuAn, dv);
            Assert.Equal("chi_tiet_du_an", nc.Trang!.Ma);
            Assert.Empty(nc.DoiTuong);
            Assert.Null(nc.TenDuAn);
            Assert.Equal(DuAn, nc.DuAnId);
        }

        [Fact]
        public async Task Dich_vu_chu_khong_noi_duoc_thi_van_dung_duoc_ngu_canh()
        {
            DichVuGia dv = new DichVuGia().TraTuy("/projects/", p => throw new DichVuChuException("tat"));
            NguCanhTrang nc = await DungAsync("business", "/du-an/" + DuAn, dv);
            Assert.Equal("chi_tiet_du_an", nc.Trang!.Ma);
            Assert.Empty(nc.DoiTuong);
        }

        [Fact]
        public async Task Bo_loc_khac_tren_url_giu_nguyen_gia_tri_va_tab_la_bi_bo()
        {
            DichVuGia dv = new DichVuGia();
            NguCanhTrang nc = await DungAsync("admin", "/admin/cai-dat?group=C%E1%BB%95ng%20link&tab=khong-co&orderId=BIMAT&vnp_X=1", dv);
            Assert.Equal("cai_dat", nc.Trang!.Ma);
            Assert.Null(nc.Tab);
            Assert.Single(nc.BoLoc);
            Assert.Contains("Cổng link", nc.BoLoc[0], StringComparison.Ordinal);
            Assert.Empty(dv.DuongDan);
        }

        [Fact]
        public async Task Trang_khong_co_doi_tuong_khong_goi_api_nao()
        {
            DichVuGia dv = new DichVuGia();
            NguCanhTrang nc = await DungAsync("labeler", "/vi?tab=rut-tien", dv);
            Assert.Equal("vi", nc.Trang!.Ma);
            Assert.Equal("rut-tien", nc.Tab);
            Assert.Empty(dv.DuongDan);
        }

        [Fact]
        public async Task Labeler_gui_trang_admin_thi_khong_khop_va_khong_nap_kien_thuc_admin()
        {
            DichVuGia dv = new DichVuGia();
            NguCanhTrang nc = await DungAsync("labeler", "/admin/cai-dat", dv);
            Assert.Null(nc.Trang);
            Assert.Empty(dv.DuongDan);

            string loiDan = LoiDan.Tao(nc, "Thứ ba, 15/12/2026");
            Assert.DoesNotContain(MoiTruongTroLy.Vai("admin").TimTheoMa("cai_dat")!.NoiDung.Substring(0, 60), loiDan, StringComparison.Ordinal);
            Assert.DoesNotContain("Cài đặt hệ thống", loiDan, StringComparison.Ordinal);
            Assert.Contains("Chưa xác định được trang", loiDan, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Trang_la_thi_khop_la_khong()
        {
            NguCanhTrang nc = await DungAsync("business", "/trang-la-hoac-moi", new DichVuGia());
            Assert.Null(nc.Trang);
        }
    }

    /// <summary>Buoc 6: loi dan chi nap kien thuc cua TRANG DANG DUNG + quy tac (ke hoach chatbot 2, 3.2).</summary>
    public sealed class LoiDanTests
    {
        [Fact]
        public void Loi_dan_co_vai_tong_quan_trang_hien_tai_ngay_va_quy_tac_so_lieu()
        {
            KienThucVai admin = MoiTruongTroLy.Vai("admin");
            NguCanhTrang nc = MoiTruongTroLy.NguCanh("admin", "/admin/cai-dat");

            string s = LoiDan.Tao(nc, "Thứ ba, 15/12/2026");

            Assert.Contains("admin", s, StringComparison.Ordinal);
            Assert.Contains(admin.TongQuan.Substring(0, 50), s, StringComparison.Ordinal);
            Assert.Contains("Cài đặt hệ thống", s, StringComparison.Ordinal);
            Assert.Contains(admin.TimTheoMa("cai_dat")!.NoiDung.Substring(0, 80), s, StringComparison.Ordinal);
            Assert.Contains("Thứ ba, 15/12/2026", s, StringComparison.Ordinal);
            Assert.Contains("tiếng Việt", s, StringComparison.Ordinal);
            Assert.Contains("KHÔNG tự tính", s, StringComparison.Ordinal);
            Assert.Contains("mo_trang", s, StringComparison.Ordinal);
            Assert.Contains("ngôn ngữ nghiệp vụ", s, StringComparison.Ordinal);
        }

        [Fact]
        public void Chi_nap_kien_thuc_cua_trang_dang_dung_khong_nap_trang_khac()
        {
            KienThucVai admin = MoiTruongTroLy.Vai("admin");
            string s = LoiDan.Tao(MoiTruongTroLy.NguCanh("admin", "/admin/cai-dat"), "hôm nay");
            foreach (KienThucTrang t in admin.Trang)
            {
                if (t.Ma == "cai_dat")
                {
                    continue;
                }

                Assert.DoesNotContain(t.NoiDung.Substring(0, 70), s, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void Tab_dang_mo_bo_loc_va_doi_tuong_duoc_dua_vao_loi_dan()
        {
            NguCanhTrang nc = MoiTruongTroLy.NguCanh("business", "/du-an/11111111-2222-3333-4444-555555555555?tab=thanh-vien");
            nc.Tab = "thanh-vien";
            nc.TabNoiDung = "Mo ta tab thanh vien";
            nc.BoLoc.Add("trạng thái: Đang chạy");
            nc.DoiTuong.Add("Tên dự án: Dự án Một");

            string s = LoiDan.Tao(nc, "hôm nay");

            Assert.Contains("Mo ta tab thanh vien", s, StringComparison.Ordinal);
            Assert.Contains("trạng thái: Đang chạy", s, StringComparison.Ordinal);
            Assert.Contains("Tên dự án: Dự án Một", s, StringComparison.Ordinal);
            Assert.Contains("hiểu là hỏi về trang", s, StringComparison.Ordinal);
            Assert.DoesNotContain("ngôn ngữ nghiệp vụ", s, StringComparison.Ordinal);
            Assert.Contains("Một dự án là một bộ câu hỏi", s, StringComparison.Ordinal);
        }
    }

    /// <summary>Quy tac loi dan sua sau danh gia: so lieu cua chinh minh → doc cong cu; hoi de hieu → kien thuc; van ban thuan.</summary>
    public sealed class LoiDanQuyTacTests
    {
        [Fact]
        public void Hoi_so_lieu_cua_chinh_minh_thi_bat_buoc_goi_cong_cu_doc_khong_chi_huong_dan_bang_chu()
        {
            string s = LoiDan.Tao(MoiTruongTroLy.NguCanh("labeler", "/viec-cua-toi"), "hôm nay");
            Assert.Contains("số liệu, số lượng hoặc tình trạng của CHÍNH HỌ", s, StringComparison.Ordinal);
            Assert.Contains("BẮT BUỘC gọi công cụ đọc", s, StringComparison.Ordinal);
        }

        [Fact]
        public void Hoi_de_hieu_thi_tra_loi_bang_kien_thuc_khong_mo_trang_va_trang_nay_lam_gi_khong_goi_cong_cu()
        {
            string s = LoiDan.Tao(MoiTruongTroLy.NguCanh("admin", "/admin/du-an"), "hôm nay");
            Assert.Contains("KHÔNG gọi mo_trang", s, StringComparison.Ordinal);
            Assert.Contains("ảnh hưởng gì", s, StringComparison.Ordinal);
            Assert.Contains("không gọi công cụ", s, StringComparison.Ordinal);
            Assert.Contains("SỐ LIỆU hoặc TRẠNG THÁI", s, StringComparison.Ordinal);
        }

        [Fact]
        public void Cam_markdown_chi_cho_dung_gach_dau_dong()
        {
            string s = LoiDan.Tao(MoiTruongTroLy.NguCanh("business", "/du-an"), "hôm nay");
            Assert.Contains("chỉ dùng \"- \" cho gạch đầu dòng", s, StringComparison.Ordinal);
            Assert.Contains("không dùng ký hiệu in đậm hay tiêu đề", s, StringComparison.Ordinal);
        }
    }

    /// <summary>Vi du mo_trang trong loi dan phai dung ma trang + tab co that (model nho bat chuoc vi du).</summary>
    public sealed class ViDuMoTrangTests
    {
        private static readonly System.Text.RegularExpressions.Regex Mau =
            new System.Text.RegularExpressions.Regex("mo_trang\\(trang=\"(?<ma>[a-z_]+)\"(, tab=\"(?<tab>[a-z-]+)\")?", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        [Fact]
        public void Vi_du_mo_trang_dung_ma_trang_va_tab_co_that()
        {
            foreach (string role in KienThucStore.CacVai)
            {
                KienThucVai vai = MoiTruongTroLy.Vai(role);
                Assert.NotEmpty(LoiDan.ViDuMoTrang(role));
                foreach (string vd in LoiDan.ViDuMoTrang(role))
                {
                    System.Text.RegularExpressions.Match kq = Mau.Match(vd);
                    Assert.True(kq.Success, vd);
                    KienThucTrang? trang = vai.TimTheoMa(kq.Groups["ma"].Value);
                    Assert.NotNull(trang);
                    if (kq.Groups["tab"].Success)
                    {
                        Assert.True(trang!.Tab.ContainsKey(kq.Groups["tab"].Value), role + ": tab khong co " + vd);
                    }
                }
            }
        }

        [Fact]
        public void Loi_dan_co_quy_tac_bat_buoc_goi_mo_trang_va_vi_du_cua_vai()
        {
            string s = LoiDan.Tao(MoiTruongTroLy.NguCanh("labeler", "/vi"), "hôm nay");
            Assert.Contains("BẮT BUỘC gọi mo_trang", s, StringComparison.Ordinal);
            Assert.Contains("mo_trang(trang=\"vi\", tab=\"rut-tien\")", s, StringComparison.Ordinal);
            Assert.DoesNotContain("duyet_rut", s, StringComparison.Ordinal);
        }
    }

    /// <summary>GET /assistant/suggestions: cau hoi mau cua trang khop, khong khop thi cua trang tong quan cua vai.</summary>
    public sealed class GoiYTests
    {
        [Fact]
        public void Trang_khop_lay_cau_hoi_mau_cua_trang_do()
        {
            KienThucVai admin = MoiTruongTroLy.Vai("admin");
            KienThucTrang chon = KhopTrang.TrangGoiY(admin, "/admin/cai-dat?group=x");
            Assert.Equal("cai_dat", chon.Ma);
            Assert.Contains("Trang này chỉnh được gì?", chon.CauHoiMau);
        }

        [Fact]
        public void Khong_khop_hoac_khong_co_page_lay_cau_hoi_mau_trang_tong_quan_cua_vai()
        {
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            Assert.Equal(labeler.TrangTongQuan.Ma, KhopTrang.TrangGoiY(labeler, "/admin/cai-dat").Ma);
            Assert.Equal(labeler.TrangTongQuan.Ma, KhopTrang.TrangGoiY(labeler, null).Ma);
            Assert.Equal(labeler.TrangTongQuan.Ma, KhopTrang.TrangGoiY(labeler, "").Ma);
        }
    }
}
