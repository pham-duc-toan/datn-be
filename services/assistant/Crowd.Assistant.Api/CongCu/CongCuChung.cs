using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.KienThuc;
using Crowd.BuildingBlocks.Auth.Jwt;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>Hai cong cu chung cua moi vai: xem_huong_dan_trang va mo_trang (ke hoach chatbot muc 4).</summary>
    public static class CongCuChung
    {
        public const string XemHuongDanTrang = "xem_huong_dan_trang";
        public const string MoTrang = "mo_trang";

        private static readonly string[] TatCa = new string[] { CrowdRoles.Business, CrowdRoles.Labeler, CrowdRoles.Admin };

        public static ThamSoCongCu ThamSoDuAn()
        {
            return new ThamSoCongCu(
                "du_an",
                "string",
                "Tên hoặc một phần tên dự án. Bỏ trống nếu người dùng không nêu tên mà đang mở trang của chính dự án đó.",
                false);
        }

        public static IEnumerable<CongCuDinhNghia> DanhSach()
        {
            yield return new CongCuDinhNghia(
                XemHuongDanTrang,
                "Xem trang nào làm gì, luật nghiệp vụ và các tab của trang. Dùng khi hỏi về MỘT TRANG khác trang đang mở, hoặc hỏi cách làm một việc.",
                TatCa,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("trang", "string", "Mã trang cần xem.", true) { Nguon = NguonGiaTri.MaTrang },
                },
                XemHuongDan);

            yield return new CongCuDinhNghia(
                MoTrang,
                "Hiện nút dẫn người dùng tới một trang để TỰ làm việc. Dùng khi người dùng muốn LÀM việc gì: tạo, sửa, duyệt, rút tiền, nạp tiền, chặn, đổi cài đặt... Bạn không tự làm các việc đó.",
                TatCa,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("trang", "string", "Mã trang cần mở.", true) { Nguon = NguonGiaTri.MaTrangMoDuoc },
                    ThamSoDuAn(),
                    new ThamSoCongCu("tab", "string", "Tab cần mở của trang (nếu trang có tab). Bỏ trống nếu không cần.", false) { Nguon = NguonGiaTri.TabCuaTrang },
                },
                MoTrangHandler);
        }

        private static Task<KetQuaCongCu> XemHuongDan(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KienThucTrang? t = b.Vai.TimTheoMa(ThamSoDoc.Chuoi(a, "trang"));
            if (t == null)
            {
                return Task.FromResult(KetQuaCongCu.LoiThamSo("Không có trang này."));
            }

            JsonObject o = new JsonObject { ["trang"] = t.Ten, ["noi_dung"] = t.NoiDung };
            if (t.Tab.Count > 0)
            {
                JsonObject tab = new JsonObject();
                foreach (KeyValuePair<string, string> kv in t.Tab)
                {
                    tab[kv.Key] = kv.Value;
                }

                o["cac_tab"] = tab;
            }

            List<HanhDongDto> the = new List<HanhDongDto>();
            if (!t.CoId)
            {
                HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, t.Ma);
                if (h != null)
                {
                    the.Add(h);
                }
            }

            return Task.FromResult(KetQuaCongCu.Ok(o, the));
        }

        private static async Task<KetQuaCongCu> MoTrangHandler(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KienThucTrang? t = b.Vai.TimTheoMa(ThamSoDoc.Chuoi(a, "trang"));
            if (t == null)
            {
                return KetQuaCongCu.LoiThamSo("Không có trang này.");
            }

            string? tab = ThamSoDoc.Chuoi(a, "tab");
            if (tab != null && !t.Tab.ContainsKey(tab))
            {
                string hopLe = t.Tab.Count == 0 ? "trang này không có tab" : "tab phải là một trong: " + string.Join(", ", t.Tab.Keys);
                return KetQuaCongCu.LoiThamSo("\"tab\" không hợp lệ — " + hopLe);
            }

            Guid? id = null;
            string? nhan = null;
            if (t.CoId)
            {
                KetQuaTimDuAn kq = await TimDuAn.GiaiAsync(b, ThamSoDoc.Chuoi(a, "du_an"), ct);
                if (!kq.Id.HasValue)
                {
                    return KetQuaCongCu.Chu(kq.ThongBao ?? "Không xác định được dự án.");
                }

                id = kq.Id;
                nhan = string.IsNullOrEmpty(kq.Ten) ? "Mở dự án" : "Mở dự án " + kq.Ten;
            }

            HanhDongDto? the = TheHanhDong.TheTrang(b.Vai, t.Ma, tab, id, nhan);
            if (the == null)
            {
                return KetQuaCongCu.LoiThamSo("Không mở được trang này.");
            }

            JsonObject o = new JsonObject
            {
                ["da_tao_nut"] = the.Label,
                ["huong_dan"] = "Nút đã hiện bên dưới câu trả lời. Nói ngắn gọn người dùng bấm nút để tự làm việc đó.",
            };
            List<HanhDongDto> ds = new List<HanhDongDto> { the };
            KetQuaCongCu ketQua = KetQuaCongCu.Ok(o, ds);
            return new KetQuaCongCu { NoiDung = ketQua.NoiDung, KetCuc = ketQua.KetCuc, The = ds, TheRo = true };
        }
    }
}
