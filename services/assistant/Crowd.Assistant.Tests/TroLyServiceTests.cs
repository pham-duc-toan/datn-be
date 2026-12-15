using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Persistence;
using Crowd.Assistant.Api.Services;
using Crowd.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Tests
{
    /// <summary>
    /// Vong hoi dap that (ke hoach chatbot 2, 3.4, 4, 7): model gia + dich vu chu gia + Postgres THAT (chi de doc 6 tin gan nhat).
    /// Can DATN_TEST_PG, khong co thi bo qua.
    /// </summary>
    public sealed class TroLyServiceTests
    {
        private static readonly Guid DuAn = new Guid("11111111-2222-3333-4444-555555555555");
        private static readonly string[] BonCongCu = new string[] { "xem_so_du", "mo_trang", "mo_trang", "mo_trang" };
        private static readonly string[] BonThamSo = new string[] { "{}", "{\"trang\":\"vi\",\"tab\":\"rut-tien\"}", "{\"trang\":\"cap_do\"}", "{\"trang\":\"viec_cua_toi\"}" };

        private sealed class Moi : IAsyncDisposable
        {
            public MoiTruongTest Nen { get; set; } = null!;

            public LlmGia Llm { get; } = new LlmGia();

            public DichVuGia DichVu { get; } = new DichVuGia();

            public LlmOptions Opt { get; } = new LlmOptions { TimeoutSeconds = 75 };

            public static async Task<Moi> TaoAsync()
            {
                Moi m = new Moi();
                m.Nen = await MoiTruongTest.TaoAsync();
                return m;
            }

            public async Task<KetQuaTraLoi> HoiAsync(string role, string text, string page, Guid? cuoc = null, string? auth = "Bearer token-nguoi-hoi", CancellationToken ct = default)
            {
                using (IServiceScope scope = Nen.Sp.CreateScope())
                {
                    AssistantDbContext db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();
                    TroLyService s = new TroLyService(
                        db,
                        Llm,
                        MoiTruongTroLy.Store,
                        MoiTruongTroLy.DanhMuc,
                        MoiTruongTroLy.DungNguCanh(DichVu),
                        DichVu,
                        Options.Create(Opt),
                        Nen.DongHo,
                        NullLogger<TroLyService>.Instance);
                    YeuCauTraLoi yc = new YeuCauTraLoi
                    {
                        UserId = Nen.NguoiA,
                        Role = role,
                        ConversationId = cuoc ?? Guid.NewGuid(),
                        Text = text,
                        Page = page,
                        Authorization = auth,
                    };
                    return await s.TraLoiAsync(yc, ct);
                }
            }

            public ValueTask DisposeAsync()
            {
                return Nen.DisposeAsync();
            }
        }

        private static string Chu(JsonObject tin)
        {
            return (string?)tin["content"] ?? string.Empty;
        }

        [PostgresFact]
        public async Task Cau_hoi_thuong_khong_can_cong_cu_tra_chu_ngay()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("Chào bạn, mình giúp được gì?");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "xin chào", "/cho");

                Assert.Equal("Chào bạn, mình giúp được gì?", kq.Text);
                Assert.Empty(kq.ToolsUsed);
                Assert.Empty(kq.Actions);
                Assert.Equal(1, m.Llm.SoLanGoi);
                Assert.NotNull(m.Llm.Tools[0]);
            }
        }

        [PostgresFact]
        public async Task Model_goi_cong_cu_thi_chay_dua_ket_qua_cho_model_ghi_tools_used_va_the()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/ledger/me/balance", "{\"availableVnd\":50000}");
                m.Llm.GoiCongCu("xem_so_du", "{}").TraChu("Số dư của bạn là 50.000 đồng.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Số dư của tôi bao nhiêu?", "/vi", null, "Bearer token-rieng");

                Assert.Equal("Số dư của bạn là 50.000 đồng.", kq.Text);
                Assert.Equal("xem_so_du", Assert.Single(kq.ToolsUsed));
                Assert.Contains(kq.Actions, a => a.Href == "/vi");
                Assert.Equal("Bearer token-rieng", m.DichVu.Authorization.Last());

                // Lan goi thu hai co kem ket qua cong cu (so tien da dinh dang) de model chep lai.
                JsonArray lanHai = m.Llm.Messages[1];
                JsonObject tin = (JsonObject)lanHai[lanHai.Count - 1]!;
                Assert.Equal("tool", (string?)tin["role"]);
                Assert.Contains("50.000 đồng", Chu(tin), StringComparison.Ordinal);
            }
        }

        [PostgresFact]
        public async Task Loi_dan_nap_kien_thuc_trang_dang_mo_va_ngay_hom_nay_theo_gio_viet_nam()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("ok");

                await m.HoiAsync("admin", "Trang này chỉnh được gì?", "/admin/cai-dat");

                string he = Chu((JsonObject)m.Llm.Messages[0][0]!);
                Assert.Equal("system", (string?)m.Llm.Messages[0][0]!["role"]);
                Assert.Contains("Cài đặt hệ thống", he, StringComparison.Ordinal);
                Assert.Contains("15/12/2026", he, StringComparison.Ordinal);
                Assert.DoesNotContain("Duyệt rút tiền: Danh sách lệnh rút", he, StringComparison.Ordinal);
            }
        }

        [PostgresFact]
        public async Task Chi_gui_sau_tin_gan_nhat_cung_cau_hoi_hien_tai()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                Guid cuoc = await m.Nen.TaoCuocAsync(m.Nen.NguoiA, "labeler");
                for (int i = 1; i <= 5; i++)
                {
                    await m.Nen.GuiAsync(m.Nen.NguoiA, cuoc, Guid.NewGuid(), "cau hoi so " + i);
                }

                // 5 cap = 10 tin (seq 1..10). Cau thu 6 chua duoc ghi: lich su = 6 tin cuoi + cau hoi hien tai.
                m.Llm.TraChu("ok");
                await m.HoiAsync("labeler", "cau hoi moi", "/vi", cuoc);

                JsonArray msgs = m.Llm.Messages[0];
                Assert.Equal(1 + 6 + 1, msgs.Count);
                Assert.Equal("cau hoi moi", Chu((JsonObject)msgs[msgs.Count - 1]!));
                Assert.Equal("user", (string?)msgs[msgs.Count - 1]!["role"]);
                Assert.Contains("tra loi 5", Chu((JsonObject)msgs[msgs.Count - 2]!), StringComparison.Ordinal);
                Assert.Contains("cau hoi so 3", msgs.ToJsonString(), StringComparison.Ordinal);
                Assert.DoesNotContain("cau hoi so 2", msgs.ToJsonString(), StringComparison.Ordinal);
            }
        }

        [PostgresFact]
        public async Task Cong_cu_cua_vai_khac_bi_tu_choi_khong_goi_api_va_khong_tinh_vao_tools_used()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/", "[]");
                m.Llm.GoiCongCu("xem_rut_tien_cho_duyet", "{}").TraChu("Mình không có công cụ đó.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Có bao nhiêu lệnh rút chờ duyệt?", "/vi");

                Assert.Empty(m.DichVu.DuongDan);
                Assert.Empty(kq.ToolsUsed);
                JsonArray lanHai = m.Llm.Messages[1];
                Assert.Contains("Không có công cụ này", Chu((JsonObject)lanHai[lanHai.Count - 1]!), StringComparison.Ordinal);
            }
        }

        [PostgresFact]
        public async Task Sai_tham_so_tra_loi_cho_model_sua_mot_lan_dung_thi_chay()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.GoiCongCu("mo_trang", "{\"trang\":\"khong_co\"}")
                    .GoiCongCu("mo_trang", "{\"trang\":\"vi\",\"tab\":\"rut-tien\"}")
                    .TraChu("Bạn bấm nút bên dưới để rút tiền nhé.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Tôi muốn rút tiền", "/vi");

                Assert.Equal("Bạn bấm nút bên dưới để rút tiền nhé.", kq.Text);
                Assert.Equal("/vi?tab=rut-tien", kq.Actions.Single().Href);
                JsonArray lanHai = m.Llm.Messages[1];
                Assert.Contains("Tham số sai", Chu((JsonObject)lanHai[lanHai.Count - 1]!), StringComparison.Ordinal);
                Assert.Empty(m.DichVu.DuongDan);
            }
        }

        [PostgresFact]
        public async Task Hua_nut_ben_duoi_ma_chua_goi_mo_trang_thi_nhac_mot_lan_roi_co_nut()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("Bạn bấm nút bên dưới để nạp tiền nhé.")
                    .GoiCongCu("mo_trang", "{\"trang\":\"vi\",\"tab\":\"nap-tien\"}")
                    .TraChu("Bạn bấm nút bên dưới để nạp tiền nhé.");

                KetQuaTraLoi kq = await m.HoiAsync("business", "Tôi muốn nạp tiền", "/chi-tieu");

                Assert.Equal("/vi?tab=nap-tien", kq.Actions.Single().Href);
                Assert.Equal(3, m.Llm.SoLanGoi);
                Assert.Equal(TroLyService.NhacGoiMoTrang, Chu((JsonObject)m.Llm.Messages[1][m.Llm.Messages[1].Count - 1]!));
            }
        }

        [Fact]
        public void Nhan_ra_cau_hoi_muon_lam_viec_va_khong_nham_cau_hoi_so_lieu()
        {
            foreach (string cau in new string[] { "Tôi muốn rút tiền", "Làm sao để nạp tiền?", "Giúp tôi tạo dự án mới", "Tôi cần duyệt các lệnh rút", "Muốn đổi phí nền tảng thì làm sao" })
            {
                Assert.True(TroLyService.MuonLamViec(cau), cau);
            }

            foreach (string cau in new string[] { "Số dư của tôi bao nhiêu?", "Tháng này tôi chi bao nhiêu?", "Dự án này tiến độ sao rồi?", "Có bao nhiêu lệnh rút đang chờ duyệt?", "Tìm dự án gán nhãn ảnh" })
            {
                Assert.False(TroLyService.MuonLamViec(cau), cau);
            }
        }

        [Fact]
        public void Cau_hoi_so_lieu_co_chu_can_hoac_duyet_van_khong_bi_coi_la_muon_lam_viec()
        {
            // A01: "cần" + "duyệt" khớp luật cũ; câu hỏi số liệu / trạng thái phải đọc công cụ, không nhắc gọi mo_trang.
            foreach (string cau in new string[]
            {
                "Hôm nay có những việc gì cần duyệt?",
                "Hôm nay có việc gì cần duyệt?",
                "Mấy lệnh rút tiền cần duyệt?",
                "Có bao nhiêu dự án cần duyệt?",
                "Bao giờ tôi cần duyệt xong hồ sơ này?",
                "Tôi cần biết lệnh rút của tôi đã duyệt chưa?",
            })
            {
                Assert.False(TroLyService.MuonLamViec(cau), cau);
            }

            // Câu muốn LÀM việc vẫn nhận ra.
            foreach (string cau in new string[] { "Tôi cần duyệt dự án này", "Tôi muốn khoá tài khoản này", "Làm sao để từ chối lệnh rút?" })
            {
                Assert.True(TroLyService.MuonLamViec(cau), cau);
            }
        }

        [PostgresFact]
        public async Task Hoi_viec_can_duyet_khong_bi_nhac_mo_trang_model_doc_so_lieu_roi_tra_loi()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/projects/pending-approval", "[]");
                m.Llm.GoiCongCu("xem_du_an_cho_duyet", "{}").TraChu("Hôm nay chưa có việc nào cần duyệt.");

                KetQuaTraLoi kq = await m.HoiAsync("admin", "Hôm nay có những việc gì cần duyệt?", "/admin");

                Assert.Equal(2, m.Llm.SoLanGoi);
                Assert.Equal("xem_du_an_cho_duyet", Assert.Single(kq.ToolsUsed));
                Assert.Equal("Hôm nay chưa có việc nào cần duyệt.", kq.Text);
                foreach (JsonArray msgs in m.Llm.Messages)
                {
                    Assert.DoesNotContain(TroLyService.NhacGoiMoTrang, msgs.ToJsonString(), StringComparison.Ordinal);
                }
            }
        }

        [PostgresFact]
        public async Task Cau_tra_loi_co_markdown_duoc_dua_ve_van_ban_thuan()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("## Tuần này\nBạn kiếm được **20.000 đồng**:\n* Làm bài: __20.000 đồng__\n*   Giới thiệu: 0 đồng\n1. Một");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Tóm tắt thu nhập tuần này giúp tôi", "/vi");

                Assert.Equal("Tuần này\nBạn kiếm được 20.000 đồng:\n- Làm bài: 20.000 đồng\n- Giới thiệu: 0 đồng\n1. Một", kq.Text);
            }
        }

        [PostgresFact]
        public async Task Muon_lam_viec_ma_model_chi_huong_dan_bang_chu_thi_nhac_goi_mo_trang()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("Bạn vào tab Rút tiền ở trang Ví nhé.")
                    .GoiCongCu("mo_trang", "{\"trang\":\"vi\",\"tab\":\"rut-tien\"}")
                    .TraChu("Bạn bấm nút bên dưới để rút tiền nhé.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Tôi muốn rút tiền", "/vi");

                Assert.Equal("/vi?tab=rut-tien", kq.Actions.Single().Href);
                Assert.Equal("Bạn bấm nút bên dưới để rút tiền nhé.", kq.Text);
            }
        }

        [PostgresFact]
        public async Task Cau_hoi_so_lieu_ma_model_chi_tra_chu_thi_nhac_goi_cong_cu_doc_khong_nhac_mo_trang()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/ledger/me/balance", "{\"availableVnd\":50000}");
                m.Llm.TraChu("Bạn hãy nhấn vào mục Ví để xem.")
                    .GoiCongCu("xem_so_du", "{}")
                    .TraChu("Số dư của bạn là 50.000 đồng.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Số dư của tôi bao nhiêu?", "/vi");

                Assert.Equal(3, m.Llm.SoLanGoi);
                string nhac = Chu((JsonObject)m.Llm.Messages[1][m.Llm.Messages[1].Count - 1]!);
                Assert.StartsWith(TroLyService.NhacGoiCongCuDoc, nhac, StringComparison.Ordinal);
                Assert.Contains("Công cụ phù hợp ở trang này: xem_so_du", nhac, StringComparison.Ordinal);
                Assert.Equal("xem_so_du", Assert.Single(kq.ToolsUsed));
                Assert.Equal("Số dư của bạn là 50.000 đồng.", kq.Text);
            }
        }

        [PostgresFact]
        public async Task Model_da_goi_cong_cu_hoac_cau_hoi_khong_phai_so_lieu_thi_khong_nhac_doc_lan_nao()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("Khoá tài khoản thì người đó không đăng nhập được.");
                KetQuaTraLoi a = await m.HoiAsync("admin", "Khoá tài khoản thì người dùng bị ảnh hưởng gì?", "/admin/nguoi-dung");
                Assert.Equal(1, m.Llm.SoLanGoi);
                Assert.Empty(a.ToolsUsed);
            }

            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/ledger/me/balance", "{\"availableVnd\":50000}");
                m.Llm.GoiCongCu("xem_so_du", "{}").TraChu("Số dư của bạn là 50.000 đồng.");
                await m.HoiAsync("labeler", "Số dư của tôi bao nhiêu?", "/vi");
                Assert.Equal(2, m.Llm.SoLanGoi);
            }
        }

        [Fact]
        public void Nhan_ra_cau_hoi_so_luong_tinh_trang_va_khong_nham_cau_hoi_de_hieu()
        {
            foreach (string cau in new string[] { "Hôm nay có những việc gì cần duyệt?", "Có bao nhiêu dự án đang chờ?", "Mấy dự án đang chạy?", "Bao giờ tôi được trả thưởng?", "Đơn của tôi được duyệt chưa?", "Đơn của tôi được duyệt chưa", "Bài làm của tôi đang ở trạng thái nào?", "Dự án này tiến độ sao rồi?" })
            {
                Assert.True(TroLyService.LaCauHoiSoLieu(cau), cau);
            }

            foreach (string cau in new string[] { "Khoá tài khoản thì người dùng bị ảnh hưởng gì?", "Trang này dùng để làm gì?", "Tôi chưa hiểu, trang này làm gì?", "Mã mời lấy ở đâu?", "Xin chào" })
            {
                Assert.False(TroLyService.LaCauHoiSoLieu(cau), cau);
            }
        }

        [PostgresFact]
        public async Task Hua_nut_nhung_model_van_khong_goi_thi_khong_nhac_lan_hai()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("Bạn bấm nút bên dưới nhé.").TraChu("Bạn bấm nút bên dưới nhé.");

                KetQuaTraLoi kq = await m.HoiAsync("business", "Tôi muốn nạp tiền", "/chi-tieu");

                Assert.Equal("Bạn bấm nút bên dưới nhé.", kq.Text);
                Assert.Equal(2, m.Llm.SoLanGoi);
                Assert.Empty(kq.Actions);
            }
        }

        [PostgresFact]
        public async Task Sai_tham_so_lan_hai_thi_dung_han_khong_goi_model_them()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.GoiCongCu("mo_trang", "{\"trang\":\"khong_co\"}").GoiCongCu("mo_trang", "{\"trang\":\"van_sai\"}");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "Tôi muốn rút tiền", "/vi");

                Assert.Equal(TroLyService.CauKhongHieuYeuCau, kq.Text);
                Assert.Equal(2, m.Llm.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Toi_da_ba_vong_cong_cu_roi_goi_lan_cuoi_khong_kem_cong_cu()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/ledger/me/balance", "{\"availableVnd\":1000}");
                m.Llm.GoiCongCu("xem_so_du", "{}").GoiCongCu("xem_so_du", "{}").GoiCongCu("xem_so_du", "{}")
                    .GoiCongCu("xem_so_du", "{}") // vong thu tu: van doi goi cong cu, nhung khong duoc chay nua
                    .TraChu("khong dung toi");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "so du", "/vi");

                Assert.Equal(4, m.Llm.SoLanGoi);
                Assert.NotNull(m.Llm.Tools[0]);
                Assert.NotNull(m.Llm.Tools[1]);
                Assert.NotNull(m.Llm.Tools[2]);
                Assert.Null(m.Llm.Tools[3]);
                Assert.Equal(3, m.DichVu.DuongDan.Count);
                Assert.Equal(TroLyService.CauMacDinh, kq.Text);
            }
        }

        [PostgresFact]
        public async Task Tra_loi_rong_thi_dung_cau_mac_dinh_va_khoi_suy_nghi_bi_cat()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.TraChu("   ");
                Assert.Equal(TroLyService.CauMacDinh, (await m.HoiAsync("labeler", "a", "/cho")).Text);

                m.Llm.TraChu("<think>nghi ngam</think>Xin chào bạn.");
                Assert.Equal("Xin chào bạn.", (await m.HoiAsync("labeler", "a", "/cho")).Text);
            }
        }

        [PostgresFact]
        public async Task Dich_vu_chu_loi_thi_model_nhan_thong_bao_ban_khong_lam_hong_ca_cau()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.TraTuy("/ledger/", p => throw new DichVuChuException("khong noi duoc"));
                m.Llm.GoiCongCu("xem_so_du", "{}").TraChu("Hệ thống đang bận, bạn thử lại sau nhé.");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "so du", "/vi");

                Assert.Equal("Hệ thống đang bận, bạn thử lại sau nhé.", kq.Text);
                JsonArray lanHai = m.Llm.Messages[1];
                Assert.Contains("bận", Chu((JsonObject)lanHai[lanHai.Count - 1]!), StringComparison.Ordinal);
            }
        }

        [PostgresFact]
        public async Task The_hanh_dong_gop_giua_mo_trang_va_the_tu_dong_bo_trung_toi_da_ba()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/ledger/me/balance", "{\"availableVnd\":1000}");
                m.Llm.GoiNhieuCongCu(
                        BonCongCu,
                        BonThamSo)
                    .TraChu("xong");

                KetQuaTraLoi kq = await m.HoiAsync("labeler", "rut tien", "/vi");

                Assert.Equal(3, kq.Actions.Count);
                Assert.Equal("/vi?tab=rut-tien", kq.Actions[0].Href);
                Assert.Equal(kq.Actions.Count, kq.Actions.Select(a => a.Href).Distinct().Count());
            }
        }

        [PostgresFact]
        public async Task Het_han_tong_thi_nem_loi_het_gio_ke_ca_khi_model_treo()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Opt.TimeoutSeconds = 1;
                m.Llm.Tuy(async (msgs, tools, ct) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);
                    return new JsonObject { ["content"] = "tre" };
                });

                LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => m.HoiAsync("labeler", "a", "/cho"));
                Assert.Equal(AssistantMetrics.KetCucHetGio, ex.KetCuc);
            }
        }

        [PostgresFact]
        public async Task Han_tong_dung_chung_cho_ca_cong_cu_goi_dich_vu_treo_cung_het_gio()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Opt.TimeoutSeconds = 1;
                m.DichVu.TraTuy("/ledger/", p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse("{}") });
                m.Llm.GoiCongCu("xem_so_du", "{}")
                    .Tuy(async (msgs, tools, ct) =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(30), ct);
                        return new JsonObject { ["content"] = "tre" };
                    });

                LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => m.HoiAsync("labeler", "so du", "/vi"));
                Assert.Equal(AssistantMetrics.KetCucHetGio, ex.KetCuc);
                Assert.Equal(2, m.Llm.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Khach_ngat_ket_noi_khong_bi_tinh_la_het_gio()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.Llm.Tuy(async (msgs, tools, ct) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);
                    return new JsonObject { ["content"] = "tre" };
                });
                using (CancellationTokenSource khach = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
                {
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => m.HoiAsync("labeler", "a", "/cho", null, "Bearer x", khach.Token));
                }
            }
        }

        [PostgresFact]
        public async Task Vai_la_khong_co_kien_thuc_thi_loi_model()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => m.HoiAsync("khach", "a", "/cho"));
                Assert.Equal(AssistantMetrics.KetCucLoiModel, ex.KetCuc);
                Assert.Equal(0, m.Llm.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Trang_du_an_cua_nguoi_thue_dua_trang_thai_vao_loi_dan_va_goi_api_bang_token_nguoi_hoi()
        {
            await using (Moi m = await Moi.TaoAsync())
            {
                m.DichVu.Tra("/projects/" + DuAn, "{\"name\":\"Phân loại ảnh mèo\",\"status\":\"running\",\"rewardVnd\":30000,\"slots\":10,\"questionCount\":12}");
                m.Llm.TraChu("ok");

                await m.HoiAsync("business", "Dự án này là dự án gì?", "/du-an/" + DuAn, null, "Bearer token-chu-du-an");

                string he = Chu((JsonObject)m.Llm.Messages[0][0]!);
                Assert.Contains("Phân loại ảnh mèo", he, StringComparison.Ordinal);
                Assert.Contains("Đang chạy", he, StringComparison.Ordinal);
                Assert.Equal("Bearer token-chu-du-an", m.DichVu.Authorization[0]);
            }
        }
    }
}
