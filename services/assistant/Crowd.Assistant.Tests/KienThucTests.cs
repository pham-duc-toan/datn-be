using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Crowd.Assistant.Api.CongCu;
using Crowd.Assistant.Api.KienThuc;

namespace Crowd.Assistant.Tests
{
    /// <summary>Nap + kiem cau truc kien thuc (ke hoach chatbot 3.2, 7): file that dung, file sai cau truc dung khoi dong voi ten file + cho sai.</summary>
    public sealed class KienThucStoreTests
    {
        private static readonly string[] CongCuMau = new string[] { "xem_huong_dan_trang", "mo_trang", "xem_so_du" };

        private static readonly string[] TrangLabeler = new string[]
        {
            "/cho", "/cho/tim-kiem", "/cho/{id}", "/da-thich", "/join", "/viec-cua-toi", "/bai-lam/{id}", "/vi", "/cap-do", "/link", "/link/{id}",
            "/link/thong-ke", "/link/api", "/link/gioi-thieu", "/tai-khoan/ho-so", "/thong-bao",
        };

        private static readonly string[] TrangAdmin = new string[]
        {
            "/admin", "/admin/du-an", "/admin/du-an/{id}", "/admin/xac-minh", "/admin/rut-tien", "/admin/chi-tien", "/admin/nap-tien",
            "/admin/nguoi-dung", "/admin/gian-lan", "/admin/link", "/admin/thong-bao", "/admin/mau", "/admin/the", "/admin/cai-dat",
            "/admin/lich-su-request", "/tai-khoan/ho-so", "/thong-bao",
        };

        private const string TrangHopLe = "{\"ma\":\"tong_quan\",\"duongDan\":\"/\",\"ten\":\"Tong quan\",\"noiDung\":\"Noi dung\",\"cauHoiMau\":[\"Cau hoi?\"]}";

        private static string Vai(string vai, params string[] trang)
        {
            return "{\"vai\":\"" + vai + "\",\"tongQuan\":\"Tong quan vai\",\"trang\":[" + string.Join(",", trang) + "]}";
        }

        private static string Trang(string ma, string duongDan, string them = "")
        {
            return "{\"ma\":\"" + ma + "\",\"duongDan\":\"" + duongDan + "\",\"ten\":\"Ten\",\"noiDung\":\"Noi dung\"," + them + "\"cauHoiMau\":[\"Cau hoi?\"]}";
        }

        private static KienThucException Loi(string json)
        {
            return Assert.Throws<KienThucException>(() => KienThucStore.DocVaKiem("business.json", json, "business", CongCuMau));
        }

        [Fact]
        public void Ba_file_that_nap_duoc_va_trang_dau_la_trang_chinh_cua_vai()
        {
            KienThucStore store = MoiTruongTroLy.Store;
            Assert.Equal("/du-an", store.TheoVai("business")!.TrangTongQuan.DuongDan);
            Assert.Equal("/cho", store.TheoVai("labeler")!.TrangTongQuan.DuongDan);
            Assert.Equal("/admin", store.TheoVai("admin")!.TrangTongQuan.DuongDan);
            Assert.Null(store.TheoVai("khach"));
        }

        [Fact]
        public void Moi_trang_cua_menu_va_trang_chi_tiet_that_deu_co_noi_dung_va_2_den_3_cau_hoi_mau()
        {
            string[] canCo = new string[]
            {
                "/du-an", "/du-an/moi", "/du-an/{id}", "/labeler-cua-toi", "/vi", "/chi-tieu", "/tai-khoan/ho-so", "/tai-khoan/xac-minh",
                "/tai-khoan/bao-mat", "/tai-khoan/thong-bao", "/thong-bao", "/nap-tien/ket-qua",
            };
            AssertCoDuongDan("business", canCo);
            AssertCoDuongDan("labeler", TrangLabeler);
            AssertCoDuongDan("admin", TrangAdmin);

            foreach (string role in KienThucStore.CacVai)
            {
                foreach (KienThucTrang t in MoiTruongTroLy.Vai(role).Trang)
                {
                    Assert.True(t.NoiDung.Length >= 60, role + "/" + t.Ma + " noi dung qua ngan");
                    Assert.InRange(t.CauHoiMau.Count, 1, 3);
                }
            }
        }

        private static void AssertCoDuongDan(string role, string[] cac)
        {
            HashSet<string> co = new HashSet<string>(MoiTruongTroLy.Vai(role).Trang.Select(t => t.DuongDan));
            foreach (string d in cac)
            {
                Assert.True(co.Contains(d), role + " thieu trang " + d);
            }
        }

        [Fact]
        public void Noi_dung_vai_admin_khong_nhac_ten_ky_thuat()
        {
            string[] cam = new string[] { "queue", "hàng đợi", "worker", "dead-letter", "json", "rabbit", "kafka", "postgres", "bảng dữ liệu", "service", "dịch vụ " };
            foreach (KienThucTrang t in MoiTruongTroLy.Vai("admin").Trang)
            {
                string het = (t.NoiDung + " " + string.Join(" ", t.Tab.Values) + " " + string.Join(" ", t.CauHoiMau)).ToLowerInvariant();
                foreach (string c in cam)
                {
                    Assert.False(het.Contains(c, StringComparison.Ordinal), "admin/" + t.Ma + " co tu ky thuat: " + c);
                }
            }
        }

        [Fact]
        public void Noi_dung_nguoi_thue_va_labeler_khong_dung_tu_cam()
        {
            string[] cam = new string[] { "tập nhãn", "iou", "đồng thuận", "doanh nghiệp" };
            foreach (string role in new string[] { "business", "labeler" })
            {
                foreach (KienThucTrang t in MoiTruongTroLy.Vai(role).Trang)
                {
                    string het = (t.NoiDung + " " + string.Join(" ", t.Tab.Values) + " " + string.Join(" ", t.CauHoiMau)).ToLowerInvariant();
                    foreach (string c in cam)
                    {
                        Assert.False(het.Contains(c, StringComparison.Ordinal), role + "/" + t.Ma + " co tu cam: " + c);
                    }
                }
            }
        }

        [Fact]
        public void File_hop_le_toi_thieu_nap_duoc()
        {
            KienThucVai v = KienThucStore.DocVaKiem("business.json", Vai("business", TrangHopLe), "business", CongCuMau);
            Assert.Single(v.Trang);
            Assert.Equal("tong_quan", v.TrangTongQuan.Ma);
        }

        [Fact]
        public void Cho_phep_chu_thich_va_dau_phay_thua()
        {
            string json = "{ // ghi chu\n\"vai\":\"business\",\"tongQuan\":\"x\",\"trang\":[" + TrangHopLe + ",]}";
            Assert.Single(KienThucStore.DocVaKiem("business.json", json, "business", CongCuMau).Trang);
        }

        [Fact]
        public void Json_hong_bao_ten_file_va_dong()
        {
            KienThucException ex = Loi("{\n\"vai\": \"business\",\n\"trang\": [ {\n");
            Assert.Contains("business.json", ex.Message, StringComparison.Ordinal);
            Assert.Contains("dòng", ex.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Sai_vai_bao_loi()
        {
            KienThucException ex = Assert.Throws<KienThucException>(() => KienThucStore.DocVaKiem("labeler.json", Vai("business", TrangHopLe), "labeler", CongCuMau));
            Assert.Contains("labeler.json", ex.Message, StringComparison.Ordinal);
            Assert.Contains("\"vai\"", ex.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Ma_trang_trung_bao_loi_o_dong_cua_trang_thu_hai()
        {
            string json = "{\n\"vai\":\"business\",\n\"tongQuan\":\"x\",\n\"trang\":[\n" + TrangHopLe + ",\n" + Trang("tong_quan", "/khac") + "\n]}";
            KienThucException ex = Loi(json);
            Assert.Contains("tong_quan", ex.Message, StringComparison.Ordinal);
            Assert.Contains("dòng 6", ex.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Duong_dan_trung_hoac_sai_dinh_dang_bi_chan()
        {
            Loi(Vai("business", Trang("a", "/x"), Trang("b", "/x")));
            Loi(Vai("business", Trang("a", "x")));
            Loi(Vai("business", Trang("a", "/x?tab=1")));
            Loi(Vai("business", Trang("a", "/x/")));
            Loi(Vai("business", Trang("a", "/x{id}")));
            Loi(Vai("business", Trang("a", "/x y")));
        }

        [Fact]
        public void Ma_trang_sai_dinh_dang_hoac_thieu_noi_dung_bi_chan()
        {
            Loi(Vai("business", Trang("Co_Hoa", "/x")));
            Loi(Vai("business", Trang("co-gach", "/x")));
            Loi(Vai("business", "{\"ma\":\"a\",\"duongDan\":\"/x\",\"ten\":\"\",\"noiDung\":\"n\",\"cauHoiMau\":[\"c\"]}"));
            Loi(Vai("business", "{\"ma\":\"a\",\"duongDan\":\"/x\",\"ten\":\"t\",\"noiDung\":\"\",\"cauHoiMau\":[\"c\"]}"));
            Loi(Vai("business", "{\"ma\":\"a\",\"duongDan\":\"/x\",\"ten\":\"t\",\"noiDung\":\"n\",\"cauHoiMau\":[]}"));
        }

        [Fact]
        public void Cong_cu_uu_tien_khong_thuoc_vai_bi_chan()
        {
            Loi(Vai("business", Trang("a", "/x", "\"congCuUuTien\":[\"xem_rut_tien_cho_duyet\"],")));
            Assert.Single(KienThucStore.DocVaKiem("business.json", Vai("business", Trang("a", "/x", "\"congCuUuTien\":[\"xem_so_du\"],")), "business", CongCuMau).Trang);
        }

        [Fact]
        public void Doi_tuong_va_loai_doi_tuong_chi_hop_le_voi_trang_co_id()
        {
            string doiTuong = "\"doiTuong\":{\"api\":\"GET /projects/{id}\",\"truong\":[{\"ten\":\"name\",\"nhan\":\"Tên\",\"kieu\":\"chu\"}]},";
            Loi(Vai("business", Trang("a", "/x", doiTuong)));
            Loi(Vai("business", Trang("a", "/x", "\"loaiDoiTuong\":\"du_an\",")));
            Loi(Vai("business", Trang("a", "/x/{id}", "\"loaiDoiTuong\":\"khac\",")));
            Loi(Vai("business", Trang("a", "/x/{id}", "\"doiTuong\":{\"api\":\"POST /x/{id}\",\"truong\":[{\"ten\":\"n\",\"nhan\":\"N\",\"kieu\":\"chu\"}]},")));
            Loi(Vai("business", Trang("a", "/x/{id}", "\"doiTuong\":{\"api\":\"GET /x/{id}\",\"truong\":[{\"ten\":\"n\",\"nhan\":\"N\",\"kieu\":\"la\"}]},")));
            Assert.Single(KienThucStore.DocVaKiem("business.json", Vai("business", Trang("a", "/x/{id}", doiTuong + "\"loaiDoiTuong\":\"du_an\",")), "business", CongCuMau).Trang);
        }

        [Fact]
        public void Nap_thu_muc_thieu_file_bao_ten_file()
        {
            string thuMuc = Path.Combine(Path.GetTempPath(), "kt_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(thuMuc);
            try
            {
                File.WriteAllText(Path.Combine(thuMuc, "business.json"), Vai("business", TrangHopLe));
                KienThucException ex = Assert.Throws<KienThucException>(() => KienThucStore.Nap(thuMuc, MoiTruongTroLy.DanhMuc.TenTheoVai()));
                Assert.True(ex.Message.Contains("labeler.json", StringComparison.Ordinal) || ex.Message.Contains("business.json", StringComparison.Ordinal), ex.Message);
            }
            finally
            {
                Directory.Delete(thuMuc, true);
            }
        }

        [Fact]
        public void Tat_ca_ma_trang_ma_cong_cu_dung_deu_co_trong_kien_thuc()
        {
            // Cac ma ma code cong cu dung de dung the hanh dong phai co that trong file kien thuc.
            string[] business = new string[] { "vi", "chi_tieu", "chi_tiet_du_an" };
            string[] labeler = new string[] { "vi", "viec_cua_toi", "cap_do", "chi_tiet_cho" };
            string[] admin = new string[] { "tong_quan", "du_an_cho_duyet", "rut_tien", "chi_tien", "xac_minh", "nap_tien", "cai_dat" };
            foreach (string ma in business)
            {
                Assert.NotNull(MoiTruongTroLy.Vai("business").TimTheoMa(ma));
            }

            foreach (string ma in labeler)
            {
                Assert.NotNull(MoiTruongTroLy.Vai("labeler").TimTheoMa(ma));
            }

            foreach (string ma in admin)
            {
                Assert.NotNull(MoiTruongTroLy.Vai("admin").TimTheoMa(ma));
            }
        }
    }

    /// <summary>Khop duong dan trang FE gui kem cau hoi voi kien thuc cua vai.</summary>
    public sealed class KhopTrangTests
    {
        private static readonly Guid Id = new Guid("11111111-2222-3333-4444-555555555555");

        [Fact]
        public void Trang_admin_khop_va_giu_nguyen_bo_loc_tren_url()
        {
            KetQuaKhop k = KhopTrang.Khop(MoiTruongTroLy.Vai("admin"), "/admin/cai-dat?group=C%E1%BB%95ng%20link");
            Assert.Equal("cai_dat", k.Trang!.Ma);
            Assert.Contains(k.Query, kv => kv.Key == "group" && kv.Value == "Cổng link");
        }

        [Fact]
        public void Trang_co_id_khop_guid_va_tab_doc_tu_query()
        {
            KetQuaKhop k = KhopTrang.Khop(MoiTruongTroLy.Vai("business"), "/du-an/" + Id + "?tab=thanh-vien");
            Assert.Equal("chi_tiet_du_an", k.Trang!.Ma);
            Assert.Equal(Id, k.Id);
            Assert.Contains(k.Query, kv => kv.Key == "tab" && kv.Value == "thanh-vien");
        }

        [Fact]
        public void Trang_co_dinh_thang_trang_co_id_va_khong_nham_voi_chu_khong_phai_guid()
        {
            KienThucVai nguoiThue = MoiTruongTroLy.Vai("business");
            Assert.Equal("tao_du_an", KhopTrang.Khop(nguoiThue, "/du-an/moi").Trang!.Ma);
            Assert.Null(KhopTrang.Khop(nguoiThue, "/du-an/khong-phai-guid").Trang);
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            Assert.Equal("tim_kiem", KhopTrang.Khop(labeler, "/cho/tim-kiem?q=anh").Trang!.Ma);
            Assert.Equal("chi_tiet_cho", KhopTrang.Khop(labeler, "/cho/" + Id).Trang!.Ma);
        }

        [Fact]
        public void Bo_dau_cham_phan_va_dau_gach_cheo_cuoi()
        {
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            Assert.Equal("vi", KhopTrang.Khop(labeler, "/vi/#abc").Trang!.Ma);
            Assert.Equal("vi", KhopTrang.Khop(labeler, "/vi?tab=rut-tien").Trang!.Ma);
        }

        [Fact]
        public void Trang_la_hoac_khong_thuoc_vai_thi_khong_khop()
        {
            Assert.Null(KhopTrang.Khop(MoiTruongTroLy.Vai("business"), "/trang-la").Trang);
            Assert.Null(KhopTrang.Khop(MoiTruongTroLy.Vai("labeler"), "/admin/cai-dat").Trang);
            Assert.Null(KhopTrang.Khop(MoiTruongTroLy.Vai("labeler"), "/admin").Trang);
            Assert.Null(KhopTrang.Khop(MoiTruongTroLy.Vai("business"), "/admin/du-an").Trang);
        }

        [Fact]
        public void La_trang_cua_vai_chi_nhan_duong_dan_noi_bo_that()
        {
            KienThucVai nguoiThue = MoiTruongTroLy.Vai("business");
            Assert.True(KhopTrang.LaTrangCuaVai(nguoiThue, "/vi?tab=nap-tien"));
            Assert.True(KhopTrang.LaTrangCuaVai(nguoiThue, "/du-an/" + Id));
            Assert.False(KhopTrang.LaTrangCuaVai(nguoiThue, "https://xau.test/vi"));
            Assert.False(KhopTrang.LaTrangCuaVai(nguoiThue, "//xau.test/vi"));
            Assert.False(KhopTrang.LaTrangCuaVai(nguoiThue, "/admin/du-an"));
            Assert.False(KhopTrang.LaTrangCuaVai(nguoiThue, "javascript:alert(1)"));
            Assert.False(KhopTrang.LaTrangCuaVai(nguoiThue, null));
        }
    }
}
