using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.CongCu;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Services;

namespace Crowd.Assistant.Tests
{
    /// <summary>Bo cong cu theo vai + luoc do gui model (ke hoach chatbot muc 4).</summary>
    public sealed class DanhMucCongCuTests
    {
        private static readonly string[] Chung = new string[] { "xem_huong_dan_trang", "mo_trang" };

        private static List<string> Ten(string vai)
        {
            return MoiTruongTroLy.DanhMuc.CuaVai(vai).Select(c => c.Ten).ToList();
        }

        [Fact]
        public void Moi_vai_co_hai_cong_cu_chung_va_toi_da_chin_cong_cu()
        {
            foreach (string vai in KienThucStore.CacVai)
            {
                List<string> ten = Ten(vai);
                Assert.Contains("xem_huong_dan_trang", ten);
                Assert.Contains("mo_trang", ten);
                Assert.InRange(ten.Count, 3, DanhMucCongCu.ToiDaMotVai);
                Assert.Equal(ten.Count, ten.Distinct().Count());
            }
        }

        [Fact]
        public void Cong_cu_rieng_cua_vai_khong_lot_sang_vai_khac()
        {
            Assert.Contains("tim_du_an", Ten("labeler"));
            Assert.DoesNotContain("tim_du_an", Ten("business"));
            Assert.DoesNotContain("tim_du_an", Ten("admin"));
            Assert.Contains("xem_tien_do", Ten("business"));
            Assert.DoesNotContain("xem_tien_do", Ten("labeler"));
            Assert.DoesNotContain("xem_tien_do", Ten("admin"));
            Assert.Contains("xem_rut_tien_cho_duyet", Ten("admin"));
            Assert.DoesNotContain("xem_rut_tien_cho_duyet", Ten("labeler"));
            Assert.DoesNotContain("xem_cai_dat", Ten("business"));
            Assert.Contains("xem_so_du", Ten("business"));
            Assert.Contains("xem_so_du", Ten("labeler"));
            Assert.DoesNotContain("xem_so_du", Ten("admin"));
        }

        [Fact]
        public void Tim_cong_cu_cua_vai_khac_tra_null()
        {
            Assert.Null(MoiTruongTroLy.DanhMuc.Tim("labeler", "xem_rut_tien_cho_duyet"));
            Assert.Null(MoiTruongTroLy.DanhMuc.Tim("business", "xem_cai_dat"));
            Assert.Null(MoiTruongTroLy.DanhMuc.Tim("admin", "tim_du_an"));
            Assert.Null(MoiTruongTroLy.DanhMuc.Tim("labeler", "tu_bia_ra"));
            Assert.Null(MoiTruongTroLy.DanhMuc.Tim("labeler", null));
            Assert.NotNull(MoiTruongTroLy.DanhMuc.Tim("labeler", "xem_so_du"));
        }

        [Fact]
        public void Luoc_do_mo_trang_la_enum_trang_cua_vai_chi_gom_trang_mo_duoc()
        {
            foreach (string vai in KienThucStore.CacVai)
            {
                KienThucVai kt = MoiTruongTroLy.Vai(vai);
                JsonArray tools = MoiTruongTroLy.DanhMuc.LuocDoChoVai(vai, kt);
                JsonObject moTrang = tools.Select(t => (JsonObject)t!).Single(t => (string?)t["function"]!["name"] == "mo_trang");
                JsonArray e = (JsonArray)moTrang["function"]!["parameters"]!["properties"]!["trang"]!["enum"]!;
                List<string?> co = e.Select(x => (string?)x).ToList();
                foreach (KienThucTrang t in kt.Trang)
                {
                    bool nenCo = !t.CoId || t.LoaiDoiTuong != null;
                    Assert.Equal(nenCo, co.Contains(t.Ma));
                }
            }
        }

        [Fact]
        public void Luoc_do_dung_dinh_dang_openai_tools_va_khong_co_ten_trang_cua_vai_khac()
        {
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            JsonArray tools = MoiTruongTroLy.DanhMuc.LuocDoChoVai("labeler", labeler);
            foreach (JsonNode? t in tools)
            {
                Assert.Equal("function", (string?)t!["type"]);
                Assert.NotNull(t["function"]!["name"]);
                Assert.Equal("object", (string?)t["function"]!["parameters"]!["type"]);
            }

            Assert.DoesNotContain("du_an_cho_duyet", tools.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain("rut_tien\"", tools.ToJsonString().Replace("rut-tien", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        }

        [Fact]
        public void Kiem_tham_so_bat_buoc_kieu_enum_va_khoang()
        {
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            CongCuDinhNghia moTrang = MoiTruongTroLy.DanhMuc.Tim("labeler", "mo_trang")!;
            JsonObject sach;

            Assert.NotEmpty(moTrang.Kiem(new JsonObject(), labeler, out sach));
            Assert.NotEmpty(moTrang.Kiem(new JsonObject { ["trang"] = "rut_tien" }, labeler, out sach));
            Assert.NotEmpty(moTrang.Kiem(new JsonObject { ["trang"] = 5 }, labeler, out sach));
            Assert.Empty(moTrang.Kiem(new JsonObject { ["trang"] = "vi", ["tab"] = "rut-tien" }, labeler, out sach));
            Assert.Equal("vi", (string?)sach["trang"]);

            CongCuDinhNghia timDuAn = MoiTruongTroLy.DanhMuc.Tim("labeler", "tim_du_an")!;
            Assert.NotEmpty(timDuAn.Kiem(new JsonObject { ["so_cau_toi_da"] = "nhieu" }, labeler, out sach));
            Assert.NotEmpty(timDuAn.Kiem(new JsonObject { ["so_cau_toi_da"] = -5 }, labeler, out sach));
            Assert.Empty(timDuAn.Kiem(new JsonObject { ["so_cau_toi_da"] = "20", ["tu_khoa"] = "ảnh" }, labeler, out sach));
            Assert.Equal(20L, (long)sach["so_cau_toi_da"]!);
            Assert.NotEmpty(timDuAn.Kiem(new JsonObject { ["tu_khoa"] = new string('a', 500) }, labeler, out sach));

            // Tham so la (khong co trong luoc do) bi bo, khong lot vao tham so sach.
            Assert.Empty(timDuAn.Kiem(new JsonObject { ["tu_khoa"] = "x", ["admin"] = true }, labeler, out sach));
            Assert.Null(sach["admin"]);
        }
    }

    /// <summary>The hanh dong: gop, bo trung, toi da 3, bo href la (ke hoach chatbot 3.7 / 7).</summary>
    public sealed class TheHanhDongTests
    {
        private static readonly Guid Id = new Guid("11111111-2222-3333-4444-555555555555");
        private static readonly string[] HrefBa = new string[] { "/vi", "/chi-tieu", "/du-an" };

        [Fact]
        public void The_trang_dung_href_tab_va_id()
        {
            KienThucVai nguoiThue = MoiTruongTroLy.Vai("business");
            Assert.Equal("/vi?tab=nap-tien", TheHanhDong.TheTrang(nguoiThue, "vi", "nap-tien")!.Href);
            Assert.Equal("/du-an/" + Id + "?tab=thanh-vien", TheHanhDong.TheTrang(nguoiThue, "chi_tiet_du_an", "thanh-vien", Id)!.Href);
            Assert.Equal("Mở dự án A", TheHanhDong.TheTrang(nguoiThue, "chi_tiet_du_an", null, Id, "Mở dự án A")!.Label);
        }

        [Fact]
        public void Tab_la_bi_bo_trang_co_id_thieu_id_hoac_trang_la_tra_null()
        {
            KienThucVai nguoiThue = MoiTruongTroLy.Vai("business");
            Assert.Equal("/vi", TheHanhDong.TheTrang(nguoiThue, "vi", "tab-bia")!.Href);
            Assert.Null(TheHanhDong.TheTrang(nguoiThue, "chi_tiet_du_an"));
            Assert.Null(TheHanhDong.TheTrang(nguoiThue, "rut_tien"));
        }

        [Fact]
        public void Gop_bo_the_trung_href_va_giu_toi_da_ba()
        {
            KienThucVai nguoiThue = MoiTruongTroLy.Vai("business");
            List<HanhDongDto> ro = new List<HanhDongDto> { new HanhDongDto { Label = "Ví", Href = "/vi" } };
            List<HanhDongDto> tuDong = new List<HanhDongDto>
            {
                new HanhDongDto { Label = "Ví lần hai", Href = "/vi" },
                new HanhDongDto { Label = "Chi tiêu", Href = "/chi-tieu" },
                new HanhDongDto { Label = "Dự án", Href = "/du-an" },
                new HanhDongDto { Label = "Hồ sơ", Href = "/tai-khoan/ho-so" },
            };

            List<HanhDongDto> kq = TheHanhDong.Gop(nguoiThue, ro, tuDong);
            Assert.Equal(3, kq.Count);
            Assert.Equal("Ví", kq[0].Label);
            Assert.Equal(string.Join(",", HrefBa), string.Join(",", kq.Select(x => x.Href)));
        }

        [Fact]
        public void Gop_bo_the_ngoai_trang_cua_vai()
        {
            KienThucVai labeler = MoiTruongTroLy.Vai("labeler");
            List<HanhDongDto> ds = new List<HanhDongDto>
            {
                new HanhDongDto { Label = "Ngoài", Href = "https://xau.test/" },
                new HanhDongDto { Label = "Admin", Href = "/admin/cai-dat" },
                new HanhDongDto { Label = "La", Href = "/khong-co-trang-nay" },
                new HanhDongDto { Label = "Hai gạch", Href = "//xau.test/vi" },
                new HanhDongDto { Label = "Ví", Href = "/vi" },
            };

            List<HanhDongDto> kq = TheHanhDong.Gop(labeler, ds, new List<HanhDongDto>());
            Assert.Single(kq);
            Assert.Equal("/vi", kq[0].Href);
        }
    }

    /// <summary>Chay tung cong cu voi dich vu chu gia: duong dan goi, token chuyen nguyen van, truong cho phep.</summary>
    public sealed class CongCuChayTests
    {
        private static readonly Guid DuAnA = new Guid("aaaaaaaa-0000-0000-0000-000000000001");
        private static readonly Guid DuAnB = new Guid("bbbbbbbb-0000-0000-0000-000000000002");
        private static readonly string[] CamNguoiXin = new string[] { "Bi Mat", "bimat@", "0909000111", "012345678901", "Nguoi Hai" };
        private static readonly string[] CamHoSo = new string[] { "Rieng Tu", "079012345678", "a@crowd.local" };

        private static async Task<KetQuaCongCu> ChayAsync(BoiCanhCongCu b, string ten, string thamSoJson)
        {
            CongCuDinhNghia cc = MoiTruongTroLy.DanhMuc.Tim(b.Role, ten)!;
            JsonObject sach;
            List<string> loi = cc.Kiem((JsonObject)JsonNode.Parse(thamSoJson)!, b.Vai, out sach);
            Assert.Empty(loi);
            return await cc.XuLy(b, sach, CancellationToken.None);
        }

        [Fact]
        public async Task Xem_so_du_labeler_goi_dung_api_chuyen_nguyen_token_va_dinh_dang_tien()
        {
            DichVuGia dv = new DichVuGia().Tra("/ledger/me/balance", "{\"businessAvailableVnd\":123456,\"escrowVnd\":7,\"availableVnd\":50000}");
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("labeler", "/vi", dv, "Bearer abc.def.ghi");

            KetQuaCongCu kq = await ChayAsync(b, "xem_so_du", "{}");

            Assert.Equal("/ledger/me/balance", Assert.Single(dv.DuongDan));
            Assert.Equal("Bearer abc.def.ghi", dv.Authorization[0]);
            Assert.Contains("50.000 đồng", kq.NoiDung, StringComparison.Ordinal);
            // Labeler khong thay so du "nguoi thue" cua minh.
            Assert.DoesNotContain("123.456", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains(kq.The, t => t.Href == "/vi");
        }

        [Fact]
        public async Task Xem_so_du_nguoi_thue_tach_vi_va_ky_quy()
        {
            DichVuGia dv = new DichVuGia().Tra("/ledger/me/balance", "{\"businessAvailableVnd\":1000000,\"escrowVnd\":250000,\"availableVnd\":50000}");
            KetQuaCongCu kq = await ChayAsync(MoiTruongTroLy.BoiCanh("business", "/du-an", dv), "xem_so_du", "{}");
            Assert.Contains("1.000.000 đồng", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("250.000 đồng", kq.NoiDung, StringComparison.Ordinal);
            Assert.DoesNotContain("50.000 đồng", kq.NoiDung.Replace("250.000 đồng", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Xem_chi_tieu_goi_khoang_thang_nay_va_dan_model_khong_tu_cong_thanh_tong()
        {
            DichVuGia dv = new DichVuGia().Tra("/ledger/me/spending/summary", "{\"depositedVnd\":2800000,\"reservedVnd\":976900,\"rewardPaidVnd\":90000,\"gatePaidVnd\":16000,\"platformFeeVnd\":29800,\"refundedVnd\":77000}");
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/chi-tieu", dv, "Bearer t", new DongHoGia());

            KetQuaCongCu kq = await ChayAsync(b, "xem_chi_tieu", "{\"khoang\":\"thang_nay\"}");

            Assert.StartsWith("/ledger/me/spending/summary?from=2026-12-01&to=2026-12-15", dv.DuongDan[0], StringComparison.Ordinal);
            Assert.Contains("2.800.000 đồng", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("976.900 đồng", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("KHÔNG cộng", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains(kq.The, t => t.Href == "/chi-tieu");
        }

        [Fact]
        public async Task Loi_403_tu_dich_vu_chu_thanh_thong_bao_khong_co_quyen_khong_lo_chi_tiet()
        {
            DichVuGia dv = new DichVuGia().TraLoi("/ledger/me/balance", 403);
            KetQuaCongCu kq = await ChayAsync(MoiTruongTroLy.BoiCanh("labeler", "/vi", dv), "xem_so_du", "{}");
            Assert.Contains("quyền", kq.NoiDung, StringComparison.Ordinal);
            Assert.NotEqual(Api.Services.AssistantMetrics.KetCucCongCuOk, kq.KetCuc);
        }

        [Fact]
        public async Task Dich_vu_chu_khong_noi_duoc_nem_ngoai_le_de_bo_dieu_phoi_doi_thanh_loi_dich_vu()
        {
            DichVuGia dv = new DichVuGia().TraTuy("/ledger/", p => throw new DichVuChuException("khong noi duoc"));
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("labeler", "/vi", dv);
            await Assert.ThrowsAsync<DichVuChuException>(() => ChayAsync(b, "xem_so_du", "{}"));
        }

        [Fact]
        public async Task Xem_yeu_cau_tham_gia_chi_tra_so_luong_khong_lo_ten_email_nguoi_xin()
        {
            string ds = "[{\"id\":\"" + Guid.NewGuid() + "\",\"displayName\":\"Nguyen Van Bi Mat\",\"email\":\"bimat@crowd.local\",\"phone\":\"0909000111\","
                + "\"cccd\":\"012345678901\",\"createdAt\":\"2026-12-10T01:00:00Z\"},{\"displayName\":\"Nguoi Hai\",\"createdAt\":\"2026-12-12T01:00:00Z\"}]";
            DichVuGia dv = new DichVuGia().Tra("/projects/" + DuAnA + "/join-requests", ds);
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, dv);

            KetQuaCongCu kq = await ChayAsync(b, "xem_yeu_cau_tham_gia", "{}");

            Assert.Contains("2", kq.NoiDung, StringComparison.Ordinal);
            foreach (string cam in CamNguoiXin)
            {
                Assert.DoesNotContain(cam, kq.NoiDung, StringComparison.Ordinal);
            }

            Assert.Contains(kq.The, t => t.Href == "/du-an/" + DuAnA + "?tab=thanh-vien");
        }

        [Fact]
        public async Task Admin_xem_xac_minh_cho_duyet_chi_tra_so_luong_va_do_cho_lau_nhat_khong_lo_so_giay_to()
        {
            string tra = "{\"items\":[{\"email\":\"a@crowd.local\",\"verification\":{\"fullName\":\"Tran Thi Rieng Tu\",\"idNumber\":\"079012345678\",\"submittedAt\":\"2026-12-13T02:00:00Z\"}}],\"total\":1,\"page\":1,\"pageSize\":100}";
            DichVuGia dv = new DichVuGia().Tra("/users/admin/identity-verifications", tra);
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("admin", "/admin", dv);

            KetQuaCongCu kq = await ChayAsync(b, "xem_xac_minh_cho_duyet", "{}");

            foreach (string cam in CamHoSo)
            {
                Assert.DoesNotContain(cam, kq.NoiDung, StringComparison.Ordinal);
            }

            Assert.Contains(kq.The, t => t.Href == "/admin/xac-minh");
        }

        [Fact]
        public async Task Mo_trang_dung_href_va_the_la_the_ro()
        {
            DichVuGia dv = new DichVuGia();
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("labeler", "/vi", dv);

            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"vi\",\"tab\":\"rut-tien\"}");

            Assert.True(kq.TheRo);
            Assert.Equal("/vi?tab=rut-tien", kq.The.Single().Href);
            Assert.Empty(dv.DuongDan);
        }

        [Fact]
        public async Task Mo_trang_tab_khong_hop_le_bi_tu_choi_khong_tao_the_va_khong_goi_api()
        {
            DichVuGia dv = new DichVuGia();
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("labeler", "/vi", dv);
            CongCuDinhNghia cc = MoiTruongTroLy.DanhMuc.Tim("labeler", "mo_trang")!;
            JsonObject sach;

            // Tab la hoan toan: luoc do (enum) chan ngay.
            Assert.NotEmpty(cc.Kiem(new JsonObject { ["trang"] = "vi", ["tab"] = "tab-bia" }, b.Vai, out sach));

            // Tab co that nhung cua trang khac: luoc do cho qua, cong cu chan.
            Assert.Empty(cc.Kiem(new JsonObject { ["trang"] = "vi", ["tab"] = "goi-y" }, b.Vai, out sach));
            KetQuaCongCu kq = await cc.XuLy(b, sach, CancellationToken.None);
            Assert.Equal(AssistantMetrics.KetCucThamSoSai, kq.KetCuc);
            Assert.Empty(kq.The);
            Assert.Empty(dv.DuongDan);
        }

        [Fact]
        public async Task Mo_trang_du_an_khong_neu_ten_dung_du_an_cua_trang_dang_mo()
        {
            DichVuGia dv = new DichVuGia();
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, dv);
            b.Trang.TenDuAn = "Dự án Một";

            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"chi_tiet_du_an\",\"tab\":\"cau-hinh\"}");

            Assert.Equal("/du-an/" + DuAnA + "?tab=cau-hinh", kq.The.Single().Href);
            Assert.Equal("Mở dự án Dự án Một", kq.The.Single().Label);
            Assert.Empty(dv.DuongDan);
        }

        [Fact]
        public async Task Mo_trang_du_an_khong_neu_ten_va_khong_o_trang_du_an_thi_hoi_lai()
        {
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/vi", new DichVuGia());
            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"chi_tiet_du_an\"}");
            Assert.Empty(kq.The);
            Assert.Contains("tên dự án", kq.NoiDung, StringComparison.Ordinal);
        }

        private static string DanhSachDuAn(params string[] ten)
        {
            JsonArray items = new JsonArray();
            Guid[] ids = new Guid[] { DuAnA, DuAnB, new Guid("cccccccc-0000-0000-0000-000000000003") };
            for (int i = 0; i < ten.Length; i++)
            {
                items.Add(new JsonObject { ["id"] = ids[i].ToString(), ["name"] = ten[i], ["status"] = "published" });
            }

            return new JsonObject { ["items"] = items, ["page"] = 1, ["pageSize"] = 100, ["total"] = ten.Length }.ToJsonString();
        }

        [Fact]
        public async Task Du_an_theo_ten_mot_khop_thi_dung_id_cua_no_khong_phan_biet_hoa_thuong_dau()
        {
            DichVuGia dv = new DichVuGia().Tra("/projects?mine=true", DanhSachDuAn("Phân loại ảnh mèo", "Nhận diện biển số"));
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an", dv);

            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"chi_tiet_du_an\",\"du_an\":\"BIEN SO\"}");

            Assert.Equal("/du-an/" + DuAnB, kq.The.Single().Href);
        }

        [Fact]
        public async Task Du_an_theo_ten_khong_khop_thi_bao_khong_thay_va_khong_tao_the()
        {
            DichVuGia dv = new DichVuGia().Tra("/projects?mine=true", DanhSachDuAn("Phân loại ảnh mèo"));
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an", dv);

            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"chi_tiet_du_an\",\"du_an\":\"xe tăng\"}");

            Assert.Empty(kq.The);
            Assert.Contains("Không thấy", kq.NoiDung, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Du_an_theo_ten_nhieu_khop_thi_liet_ke_de_hoi_lai_khong_doan()
        {
            DichVuGia dv = new DichVuGia().Tra("/projects?mine=true", DanhSachDuAn("Ảnh chó", "Ảnh mèo"));
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an", dv);

            KetQuaCongCu kq = await ChayAsync(b, "mo_trang", "{\"trang\":\"chi_tiet_du_an\",\"du_an\":\"ảnh\"}");

            Assert.Empty(kq.The);
            Assert.Contains("Ảnh chó", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("Ảnh mèo", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("2 dự án", kq.NoiDung, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Du_an_cua_labeler_tim_trong_cho_con_cua_admin_tim_trong_danh_sach_cho_duyet()
        {
            DichVuGia dvLabeler = new DichVuGia().Tra("/projects/search", DanhSachDuAn("Gán nhãn ảnh y tế"));
            KetQuaCongCu a = await ChayAsync(MoiTruongTroLy.BoiCanh("labeler", "/cho", dvLabeler), "mo_trang", "{\"trang\":\"chi_tiet_cho\",\"du_an\":\"ảnh y tế\"}");
            Assert.Equal("/cho/" + DuAnA, a.The.Single().Href);
            Assert.StartsWith("/projects/search?", dvLabeler.DuongDan[0], StringComparison.Ordinal);

            DichVuGia dvAdmin = new DichVuGia().Tra("/projects/pending-approval", "[{\"id\":\"" + DuAnB + "\",\"name\":\"Dự án chờ\",\"updatedAt\":\"2026-12-14T00:00:00Z\"}]");
            KetQuaCongCu b = await ChayAsync(MoiTruongTroLy.BoiCanh("admin", "/admin", dvAdmin), "mo_trang", "{\"trang\":\"chi_tiet_du_an_admin\",\"du_an\":\"chờ\"}");
            Assert.Equal("/admin/du-an/" + DuAnB, b.The.Single().Href);
        }

        private static string DsChoJson(int soDuAn)
        {
            JsonArray items = new JsonArray();
            for (int i = 0; i < soDuAn; i++)
            {
                items.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["name"] = "Dự án mở " + i, ["modality"] = "text", ["rewardVnd"] = 3000, ["questionCount"] = 5, ["slots"] = 10 });
            }

            return new JsonObject { ["items"] = items, ["page"] = 1, ["pageSize"] = 10, ["total"] = soDuAn }.ToJsonString();
        }

        [Fact]
        public void Tim_du_an_mo_ta_tham_so_loc_dan_model_chi_dat_khi_co_con_so_cu_the()
        {
            CongCuDinhNghia timDuAn = MoiTruongTroLy.DanhMuc.Tim("labeler", "tim_du_an")!;
            foreach (ThamSoCongCu t in timDuAn.ThamSos)
            {
                if (t.Ten == "thuong_toi_thieu" || t.Ten == "so_cau_toi_da")
                {
                    Assert.Contains("CHỈ đặt khi người dùng nêu con số cụ thể", t.MoTa, StringComparison.Ordinal);
                }
            }
        }

        [Fact]
        public async Task Tim_du_an_loc_theo_thuong_ma_rong_thi_tim_lai_khong_loc_va_noi_ro_trong_ket_qua()
        {
            DichVuGia dv = new DichVuGia().TraTuy("/projects/search", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(DsChoJson(p.Contains("minReward=", StringComparison.Ordinal) ? 0 : 2)) });
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("labeler", "/cho", dv);

            KetQuaCongCu kq = await ChayAsync(b, "tim_du_an", "{\"thuong_toi_thieu\":500000}");

            Assert.Equal(2, dv.DuongDan.Count);
            Assert.Contains("minReward=500000", dv.DuongDan[0], StringComparison.Ordinal);
            Assert.DoesNotContain("minReward", dv.DuongDan[1], StringComparison.Ordinal);
            Assert.Contains("Không có dự án nào có thưởng từ 500.000 đồng mỗi bài", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("Dự án mở 1", kq.NoiDung, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Tim_du_an_nguoi_dung_khong_neu_con_so_thi_bo_loc_so_model_tu_bia()
        {
            DichVuGia dv = new DichVuGia().TraTuy("/projects/search", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(DsChoJson(2)) });
            BoiCanhCongCu b = new BoiCanhCongCu("labeler", Guid.NewGuid(), "Bearer t", MoiTruongTroLy.Vai("labeler"), MoiTruongTroLy.NguCanh("labeler", "/cho"), dv, new DongHoGia())
            {
                CauHoi = "Có dự án nào thưởng cao đang mở không?",
            };

            KetQuaCongCu kq = await ChayAsync(b, "tim_du_an", "{\"thuong_toi_thieu\":500000,\"so_cau_toi_da\":3}");

            Assert.Single(dv.DuongDan);
            Assert.DoesNotContain("minReward", dv.DuongDan[0], StringComparison.Ordinal);
            Assert.DoesNotContain("maxQuestions", dv.DuongDan[0], StringComparison.Ordinal);
            Assert.Contains("Đừng nhắc bất kỳ mức thưởng", kq.NoiDung, StringComparison.Ordinal);

            // Nguoi dung neu con so thi giu loc.
            DichVuGia dv2 = new DichVuGia().TraTuy("/projects/search", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(DsChoJson(2)) });
            BoiCanhCongCu b2 = new BoiCanhCongCu("labeler", Guid.NewGuid(), "Bearer t", MoiTruongTroLy.Vai("labeler"), MoiTruongTroLy.NguCanh("labeler", "/cho"), dv2, new DongHoGia())
            {
                CauHoi = "Dự án nào thưởng từ 20000 đồng?",
            };
            await ChayAsync(b2, "tim_du_an", "{\"thuong_toi_thieu\":20000}");
            Assert.Contains("minReward=20000", dv2.DuongDan[0], StringComparison.Ordinal);
        }

        [Fact]
        public async Task Tim_du_an_co_ket_qua_hoac_khong_loc_thi_khong_tim_lai()
        {
            DichVuGia dv = new DichVuGia().TraTuy("/projects/search", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(DsChoJson(1)) });
            KetQuaCongCu coKq = await ChayAsync(MoiTruongTroLy.BoiCanh("labeler", "/cho", dv), "tim_du_an", "{\"thuong_toi_thieu\":1000}");
            Assert.Single(dv.DuongDan);
            Assert.DoesNotContain("luu_y", coKq.NoiDung, StringComparison.Ordinal);

            DichVuGia rong = new DichVuGia().TraTuy("/projects/search", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(DsChoJson(0)) });
            await ChayAsync(MoiTruongTroLy.BoiCanh("labeler", "/cho", rong), "tim_du_an", "{\"tu_khoa\":\"xyz\"}");
            Assert.Single(rong.DuongDan);
        }

        [Fact]
        public async Task Xem_tien_do_co_cau_tom_tat_day_du_so_suat_va_cac_con_so_chinh()
        {
            DichVuGia dv = new DichVuGia()
                .Tra("/tasks/projects/" + DuAnA + "/progress", "{\"phase\":\"open\",\"slots\":3,\"submitted\":1,\"inProgress\":0,\"expired\":0,\"questionCount\":4}")
                .Tra("/projects/" + DuAnA, "{\"name\":\"Dự án Một\",\"status\":\"running\"}");
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, dv);

            KetQuaCongCu kq = await ChayAsync(b, "xem_tien_do", "{}");

            Assert.Contains("3 suất, 1 bài đã nộp, 0 bài đang làm, 0 bài hết giờ", kq.NoiDung, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Xem_san_sang_du_an_dang_chay_noi_da_dang_va_khong_liet_ke_dieu_kien()
        {
            DichVuGia dv = new DichVuGia()
                .Tra("/projects/" + DuAnA + "/readiness", "{\"ready\":true,\"missing\":[],\"sampleCount\":10,\"questionCount\":5,\"estimatedCostVnd\":78000}")
                .Tra("/projects/" + DuAnA, "{\"id\":\"" + DuAnA + "\",\"name\":\"Dự án Một\",\"status\":\"running\"}");
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, dv);

            KetQuaCongCu kq = await ChayAsync(b, "xem_san_sang", "{}");

            Assert.Contains("Dự án đã được đăng", kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains("Đang chạy", kq.NoiDung, StringComparison.Ordinal);
            Assert.DoesNotContain("con_thieu", kq.NoiDung, StringComparison.Ordinal);
            Assert.DoesNotContain("san_sang_gui_duyet", kq.NoiDung, StringComparison.Ordinal);
            Assert.DoesNotContain("/readiness", string.Join(",", dv.DuongDan), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Xem_san_sang_du_an_cho_duyet_noi_trang_thai_con_ban_nhap_moi_liet_ke_con_thieu()
        {
            DichVuGia choDuyet = new DichVuGia().Tra("/projects/" + DuAnA, "{\"name\":\"Dự án Một\",\"status\":\"pendingApproval\"}");
            KetQuaCongCu a = await ChayAsync(MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, choDuyet), "xem_san_sang", "{}");
            Assert.Contains("Chờ admin duyệt", a.NoiDung, StringComparison.Ordinal);
            Assert.DoesNotContain("san_sang_gui_duyet", a.NoiDung, StringComparison.Ordinal);

            DichVuGia nhap = new DichVuGia()
                .Tra("/projects/" + DuAnA + "/readiness", "{\"ready\":false,\"missing\":[\"chua_co_cau_hoi\"],\"sampleCount\":0,\"questionCount\":0}")
                .Tra("/projects/" + DuAnA, "{\"name\":\"Dự án Một\",\"status\":\"draft\"}");
            KetQuaCongCu b = await ChayAsync(MoiTruongTroLy.BoiCanh("business", "/du-an/" + DuAnA, nhap), "xem_san_sang", "{}");
            Assert.Contains("Chưa sẵn sàng", b.NoiDung, StringComparison.Ordinal);
            Assert.Contains("Còn công cụ chưa có câu hỏi", b.NoiDung, StringComparison.Ordinal);
            Assert.Contains("Nháp", b.NoiDung, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Xem_huong_dan_trang_tra_noi_dung_dung_trang_va_the_neu_trang_khong_co_id()
        {
            BoiCanhCongCu b = MoiTruongTroLy.BoiCanh("admin", "/admin", new DichVuGia());
            KetQuaCongCu kq = await ChayAsync(b, "xem_huong_dan_trang", "{\"trang\":\"cai_dat\"}");
            Assert.Contains(MoiTruongTroLy.Vai("admin").TimTheoMa("cai_dat")!.Ten, kq.NoiDung, StringComparison.Ordinal);
            Assert.Contains(kq.The, t => t.Href == "/admin/cai-dat");
        }
    }
}
