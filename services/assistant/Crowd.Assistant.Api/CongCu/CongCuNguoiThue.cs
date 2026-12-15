using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Services;
using Crowd.Assistant.Api.Helpers;
using Crowd.BuildingBlocks.Auth.Jwt;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>
    /// Cong cu DOC cua nguoi thue (ke hoach chatbot muc 4), cong them xem_so_du dung chung voi labeler (khai bao o CongCuLabeler).
    /// Cong cu theo du an nhan TEN du an; khong noi ten ma dang o trang mot du an thi dung du an do.
    /// </summary>
    public static class CongCuNguoiThue
    {
        private static readonly string[] NguoiThue = new string[] { CrowdRoles.Business };
        private static readonly string[] TrangThaiDuAn = new string[] { "nhap", "cho_duyet", "dang_chay", "tam_dung", "dang_cham", "hoan_thanh", "da_huy" };
        private static readonly string[] KhoangChiTieu = new string[] { "thang_nay", "12_thang" };

        // Ma "con thieu" khi gui duyet → cau tieng Viet (cung noi dung voi FE, READINESS_LABEL).
        private static readonly Dictionary<string, string> ConThieu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["chua_co_tap_nhan"] = "Chưa có cách trả lời (công cụ gán nhãn)",
            ["chua_co_cau_hoi"] = "Còn công cụ chưa có câu hỏi",
            ["chua_cau_hinh_gia"] = "Chưa cấu hình tiền thưởng / số suất",
            ["chua_co_du_lieu"] = "Chưa có dữ liệu",
            ["du_lieu_dang_xu_ly"] = "Dữ liệu đang xử lý",
            ["deadline_da_qua"] = "Hạn chót đã qua",
            ["han_chot_qua_xa"] = "Hạn chót xa hơn mức tối đa cho phép",
            ["thieu_cau_hoi_vang_cho_test"] = "Thiếu câu vàng cho bài test đầu vào",
            ["thuong_duoi_toi_thieu"] = "Tiền thưởng mỗi suất dưới mức tối thiểu",
            ["so_suat_khong_hop_le"] = "Số suất nằm ngoài giới hạn",
            ["qua_nhieu_cau"] = "Quá nhiều câu hỏi cho một bài",
            ["chua_cau_hinh_cong_link"] = "Cổng link chưa có đơn giá / ngân sách",
            ["cong_cu_khong_hop_cong_link"] = "Có công cụ không dùng được trên cổng link",
            ["thieu_cau_vang_cong_link"] = "Cổng link cần câu vàng kiểm tra chất lượng",
        };

        public static IEnumerable<CongCuDinhNghia> DanhSach()
        {
            yield return new CongCuDinhNghia(
                "xem_du_an_cua_toi",
                "Liệt kê dự án của người thuê: tên, trạng thái, hạn chót. Có thể lọc theo trạng thái.",
                NguoiThue,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("trang_thai", "string", "Chỉ lấy dự án ở trạng thái này (bỏ trống = tất cả).", false)
                    {
                        GiaTri = TrangThaiDuAn,
                    },
                },
                XemDuAnCuaToi);

            yield return new CongCuDinhNghia(
                "xem_tien_do",
                "Xem tiến độ một dự án: số suất, bao nhiêu bài đã nộp / đang làm, giai đoạn, hạn chót.",
                NguoiThue,
                new ThamSoCongCu[] { CongCuChung.ThamSoDuAn() },
                XemTienDo);

            yield return new CongCuDinhNghia(
                "xem_san_sang",
                "Xem dự án còn là bản nháp đã sẵn sàng gửi duyệt chưa và còn thiếu những mục nào; dự án đã đăng thì báo trạng thái hiện tại.",
                NguoiThue,
                new ThamSoCongCu[] { CongCuChung.ThamSoDuAn() },
                XemSanSang);

            yield return new CongCuDinhNghia(
                "xem_chi_phi_du_an",
                "Xem tiền của một dự án: đã ký quỹ, đã trả thưởng, còn lại.",
                NguoiThue,
                new ThamSoCongCu[] { CongCuChung.ThamSoDuAn() },
                XemChiPhiDuAn);

            yield return new CongCuDinhNghia(
                "xem_chi_tieu",
                "Xem người thuê đã nạp, ký quỹ, trả thưởng và phí bao nhiêu: tháng này, hoặc theo từng tháng trong 12 tháng gần nhất.",
                NguoiThue,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("khoang", "string", "thang_nay = tổng từ đầu tháng; 12_thang = từng tháng trong 12 tháng gần nhất.", true)
                    {
                        GiaTri = KhoangChiTieu,
                    },
                },
                XemChiTieu);

            yield return new CongCuDinhNghia(
                "xem_yeu_cau_tham_gia",
                "Xem một dự án đang có bao nhiêu đơn xin tham gia chờ duyệt và đơn nào chờ lâu nhất (không có tên người xin).",
                NguoiThue,
                new ThamSoCongCu[] { CongCuChung.ThamSoDuAn() },
                XemYeuCauThamGia);
        }

        private static List<HanhDongDto> TheDuAn(BoiCanhCongCu b, Guid id, string? ten, string? tab = null)
        {
            List<HanhDongDto> kq = new List<HanhDongDto>();
            HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, "chi_tiet_du_an", tab, id, string.IsNullOrEmpty(ten) ? "Mở dự án" : "Mở dự án " + HienThi.CatChu(ten, 40));
            if (h != null)
            {
                kq.Add(h);
            }

            return kq;
        }

        private static async Task<KetQuaCongCu> XemDuAnCuaToi(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            string duongDan = "/projects?mine=true&pageSize=" + CongCuLabeler.ToiDaDong;
            string? trangThai = HienThi.MaTrangThaiDuAn(ThamSoDoc.Chuoi(a, "trang_thai"));
            if (trangThai != null)
            {
                duongDan += "&status=" + trangThai;
            }

            PhanHoiDichVu ph = await b.GetAsync(duongDan, ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            JsonArray? ds = g == null ? null : g["items"] as JsonArray;
            if (g == null || ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được danh sách dự án.");
            }

            JsonArray items = new JsonArray();
            List<HanhDongDto> the = new List<HanhDongDto>();
            foreach (JsonNode? n in ds)
            {
                if (n == null || items.Count >= CongCuLabeler.ToiDaDong)
                {
                    continue;
                }

                string ten = JsonDoc.Chuoi(n["name"]) ?? "Dự án";
                JsonObject d = new JsonObject
                {
                    ["ten"] = ten,
                    ["trang_thai"] = HienThi.TrangThaiDuAnVn(JsonDoc.Chuoi(n["status"])),
                    ["loai_du_lieu"] = HienThi.LoaiDuLieuVn(JsonDoc.Chuoi(n["modality"])),
                    ["so_suat"] = JsonDoc.So(n["slots"]) ?? 0,
                    ["so_cau_moi_bai"] = JsonDoc.So(n["questionCount"]) ?? 0,
                };
                DateTimeOffset? han = JsonDoc.Ngay(n["deadline"]);
                JsonDoc.Them(d, "han_chot", han.HasValue ? HienThi.Ngay(han.Value) : null);
                items.Add(d);

                Guid id;
                string? idChu = JsonDoc.Chuoi(n["id"]);
                if (the.Count < TheHanhDong.ToiDa && idChu != null && Guid.TryParse(idChu, out id))
                {
                    the.AddRange(TheDuAn(b, id, ten));
                }
            }

            JsonObject o = new JsonObject { ["tong_so_du_an_phu_hop"] = JsonDoc.So(g["total"]) ?? items.Count, ["du_an"] = items };
            return KetQuaCongCu.Ok(o, the);
        }

        /// <summary>Chon du an tu tham so du_an (hoac trang dang mo) → (id, ten) hoac ket qua giai thich cho model.</summary>
        private static async Task<KetQuaTimDuAn> ChonDuAn(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            return await TimDuAn.GiaiAsync(b, ThamSoDoc.Chuoi(a, "du_an"), ct);
        }

        private static async Task<KetQuaCongCu> XemTienDo(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KetQuaTimDuAn da = await ChonDuAn(b, a, ct);
            if (!da.Id.HasValue)
            {
                return KetQuaCongCu.Chu(da.ThongBao ?? "Không xác định được dự án.");
            }

            PhanHoiDichVu ph = await b.GetAsync("/tasks/projects/" + da.Id.Value + "/progress", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được tiến độ.");
            }

            JsonObject o = new JsonObject();
            JsonDoc.Them(o, "du_an", da.Ten);
            // Cau tom tat dung san de model chep du cac so chinh (model nho hay chi nhac mot vai so khi tra loi bang van xuoi).
            o["tom_tat"] = HienThi.GiaiDoanVn(JsonDoc.Chuoi(g["phase"])) + ": " + (JsonDoc.So(g["slots"]) ?? 0) + " suất, "
                + (JsonDoc.So(g["submitted"]) ?? 0) + " bài đã nộp, " + (JsonDoc.So(g["inProgress"]) ?? 0) + " bài đang làm, "
                + (JsonDoc.So(g["expired"]) ?? 0) + " bài hết giờ.";
            o["giai_doan"] = HienThi.GiaiDoanVn(JsonDoc.Chuoi(g["phase"]));
            o["so_suat"] = JsonDoc.So(g["slots"]) ?? 0;
            o["so_cau_moi_bai"] = JsonDoc.So(g["questionCount"]) ?? 0;
            o["bai_da_nop"] = JsonDoc.So(g["submitted"]) ?? 0;
            o["bai_dang_lam"] = JsonDoc.So(g["inProgress"]) ?? 0;
            o["bai_het_gio"] = JsonDoc.So(g["expired"]) ?? 0;
            long? dat = JsonDoc.So(g["passedCount"]);
            if (dat.HasValue)
            {
                o["bai_dat"] = dat.Value;
            }

            DateTimeOffset? han = JsonDoc.Ngay(g["deadline"]);
            JsonDoc.Them(o, "han_chot", han.HasValue ? HienThi.Ngay(han.Value) : null);
            DateTimeOffset? duKien = JsonDoc.Ngay(g["estimatedCompletionAt"]);
            JsonDoc.Them(o, "du_kien_xong", duKien.HasValue ? HienThi.Ngay(duKien.Value) : null);
            return KetQuaCongCu.Ok(o, TheDuAn(b, da.Id.Value, da.Ten));
        }

        private static async Task<KetQuaCongCu> XemSanSang(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KetQuaTimDuAn da = await ChonDuAn(b, a, ct);
            if (!da.Id.HasValue)
            {
                return KetQuaCongCu.Chu(da.ThongBao ?? "Không xác định được dự án.");
            }

            // Danh sach "con thieu" chi co nghia voi du an con BAN NHAP: du an da dang / dang chay thi khong con gi de gui duyet.
            // Doc trang thai truoc, de model khong noi "du dieu kien gui duyet" voi mot du an da dang.
            PhanHoiDichVu duAn = await b.GetAsync("/projects/" + da.Id.Value, ct);
            KetQuaCongCu? loiDuAn = JsonDoc.LoiPhanHoi(duAn);
            if (loiDuAn != null)
            {
                return loiDuAn;
            }

            JsonObject? goc = duAn.Body as JsonObject;
            string? maTrangThai = goc == null ? null : JsonDoc.Chuoi(goc["status"]);
            string trangThaiVn = HienThi.TrangThaiDuAnVn(maTrangThai);
            if (maTrangThai != null && !string.Equals(maTrangThai, "draft", StringComparison.OrdinalIgnoreCase))
            {
                JsonObject daDang = new JsonObject();
                JsonDoc.Them(daDang, "du_an", da.Ten);
                daDang["trang_thai_du_an"] = trangThaiVn;
                bool daDuocDang = string.Equals(maTrangThai, "running", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(maTrangThai, "paused", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(maTrangThai, "grading", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(maTrangThai, "completed", StringComparison.OrdinalIgnoreCase);
                daDang["ket_luan"] = (daDuocDang ? "Dự án đã được đăng, hiện ở trạng thái \"" + trangThaiVn + "\"" : "Dự án đang ở trạng thái \"" + trangThaiVn + "\"")
                    + ", không còn là bản nháp nên không cần gửi duyệt nữa. KHÔNG nói là dự án \"đủ điều kiện gửi duyệt\".";
                return KetQuaCongCu.Ok(daDang, TheDuAn(b, da.Id.Value, da.Ten));
            }

            PhanHoiDichVu ph = await b.GetAsync("/projects/" + da.Id.Value + "/readiness", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được tình trạng sẵn sàng.");
            }

            bool san = JsonDoc.Logic(g["ready"]) == true;
            JsonObject o = new JsonObject();
            JsonDoc.Them(o, "du_an", da.Ten);
            o["trang_thai_du_an"] = trangThaiVn;
            o["san_sang_gui_duyet"] = san ? "Đã sẵn sàng" : "Chưa sẵn sàng";
            JsonArray thieu = new JsonArray();
            JsonArray? ds = g["missing"] as JsonArray;
            if (ds != null)
            {
                foreach (JsonNode? n in ds)
                {
                    string? ma = JsonDoc.Chuoi(n);
                    string? vn;
                    if (ma != null)
                    {
                        thieu.Add(ConThieu.TryGetValue(ma, out vn) ? vn : "Một mục chưa đạt (" + ma + ")");
                    }
                }
            }

            o["con_thieu"] = thieu;
            o["so_muc_du_lieu"] = JsonDoc.So(g["sampleCount"]) ?? 0;
            o["so_cau_hoi"] = JsonDoc.So(g["questionCount"]) ?? 0;
            long? chiPhi = JsonDoc.So(g["estimatedCostVnd"]);
            if (chiPhi.HasValue)
            {
                o["tien_ky_quy_du_kien"] = HienThi.Tien(chiPhi.Value);
            }

            return KetQuaCongCu.Ok(o, TheDuAn(b, da.Id.Value, da.Ten));
        }

        /// <summary>Cac khoan tien tinh rieng (nap, ky quy, tra thuong, hoan...): model nho hay tu cong thanh "tong chi" sai.</summary>
        private const string LuuYKhongCong = "Các khoản này tính riêng. KHÔNG cộng, trừ hay suy ra tổng; chỉ nêu từng khoản đúng như trên.";

        private static async Task<KetQuaCongCu> XemChiPhiDuAn(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KetQuaTimDuAn da = await ChonDuAn(b, a, ct);
            if (!da.Id.HasValue)
            {
                return KetQuaCongCu.Chu(da.ThongBao ?? "Không xác định được dự án.");
            }

            PhanHoiDichVu ph = await b.GetAsync("/ledger/projects/" + da.Id.Value + "/cost", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được chi phí dự án.");
            }

            JsonObject o = new JsonObject();
            JsonDoc.Them(o, "du_an", da.Ten);
            o["da_ky_quy"] = HienThi.Tien(JsonDoc.So(g["reservedVnd"]) ?? 0);
            o["con_lai_trong_ky_quy"] = HienThi.Tien(JsonDoc.So(g["balanceVnd"]) ?? 0);
            o["da_tra_thuong_cho_nguoi_lam"] = HienThi.Tien(JsonDoc.So(g["spentRewardsVnd"]) ?? 0);
            o["da_tra_cho_cong_link"] = HienThi.Tien(JsonDoc.So(g["spentGateVnd"]) ?? 0);
            o["da_hoan_ve_vi"] = HienThi.Tien(JsonDoc.So(g["returnedVnd"]) ?? 0);
            o["so_suat"] = JsonDoc.So(g["slots"]) ?? 0;
            o["thuong_moi_suat"] = HienThi.Tien(JsonDoc.So(g["rewardPerAttemptVnd"]) ?? 0);
            o["phi_nen_tang_moi_suat"] = HienThi.Tien(JsonDoc.So(g["platformFeePerAttemptVnd"]) ?? 0);
            o["so_bai_da_tra_thuong"] = JsonDoc.So(g["paidAttempts"]) ?? 0;
            o["luu_y"] = LuuYKhongCong;

            List<HanhDongDto> the = new List<HanhDongDto>();
            HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, "chi_tieu");
            if (h != null)
            {
                the.Add(h);
            }

            return KetQuaCongCu.Ok(o, the);
        }

        private static async Task<KetQuaCongCu> XemChiTieu(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            bool theoThang = ThamSoDoc.Chuoi(a, "khoang") == "12_thang";
            DateOnly den = b.HomNayVn;
            DateOnly tu = theoThang ? new DateOnly(den.Year, den.Month, 1).AddMonths(-11) : new DateOnly(den.Year, den.Month, 1);
            string truyVan = "?from=" + tu.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "&to=" + den.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            PhanHoiDichVu ph = await b.GetAsync(theoThang ? "/ledger/me/spending/monthly" + truyVan : "/ledger/me/spending/summary" + truyVan, ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được thống kê chi tiêu.");
            }

            JsonObject o = new JsonObject();
            if (theoThang)
            {
                JsonArray cacThang = new JsonArray();
                JsonArray? ds = g["items"] as JsonArray;
                if (ds != null)
                {
                    foreach (JsonNode? n in ds)
                    {
                        if (n == null)
                        {
                            continue;
                        }

                        cacThang.Add(new JsonObject
                        {
                            ["thang"] = JsonDoc.Chuoi(n["month"]) ?? string.Empty,
                            ["thuong_nguoi_lam"] = HienThi.Tien(JsonDoc.So(n["rewardPaidVnd"]) ?? 0),
                            ["cong_link"] = HienThi.Tien(JsonDoc.So(n["gatePaidVnd"]) ?? 0),
                            ["phi_nen_tang"] = HienThi.Tien(JsonDoc.So(n["platformFeeVnd"]) ?? 0),
                        });
                    }
                }

                o["khoang"] = "12 tháng gần nhất";
                o["theo_thang"] = cacThang;
            }
            else
            {
                o["khoang"] = "tháng này (từ " + tu.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + " đến " + den.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + ")";
                o["da_nap"] = HienThi.Tien(JsonDoc.So(g["depositedVnd"]) ?? 0);
                o["da_ky_quy"] = HienThi.Tien(JsonDoc.So(g["reservedVnd"]) ?? 0);
                o["da_tra_thuong_cho_nguoi_lam"] = HienThi.Tien(JsonDoc.So(g["rewardPaidVnd"]) ?? 0);
                o["da_tra_cong_link"] = HienThi.Tien(JsonDoc.So(g["gatePaidVnd"]) ?? 0);
                o["phi_nen_tang"] = HienThi.Tien(JsonDoc.So(g["platformFeeVnd"]) ?? 0);
                o["da_hoan_ve_vi"] = HienThi.Tien(JsonDoc.So(g["refundedVnd"]) ?? 0);
            }

            o["luu_y"] = LuuYKhongCong;

            List<HanhDongDto> the = new List<HanhDongDto>();
            HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, "chi_tieu");
            if (h != null)
            {
                the.Add(h);
            }

            return KetQuaCongCu.Ok(o, the);
        }

        private static async Task<KetQuaCongCu> XemYeuCauThamGia(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            KetQuaTimDuAn da = await ChonDuAn(b, a, ct);
            if (!da.Id.HasValue)
            {
                return KetQuaCongCu.Chu(da.ThongBao ?? "Không xác định được dự án.");
            }

            PhanHoiDichVu ph = await b.GetAsync("/projects/" + da.Id.Value + "/join-requests?status=pending", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonArray? ds = ph.Body as JsonArray;
            if (ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được các đơn xin tham gia.");
            }

            // Chi dem + don cho lau nhat: khong tra ten / cap / uy tin nguoi xin (du lieu ca nhan nam o man duyet).
            DateTimeOffset? cuNhat = null;
            foreach (JsonNode? n in ds)
            {
                DateTimeOffset? t = JsonDoc.Ngay(n == null ? null : n["createdAt"]);
                if (t.HasValue && (!cuNhat.HasValue || t.Value < cuNhat.Value))
                {
                    cuNhat = t;
                }
            }

            JsonObject o = new JsonObject();
            JsonDoc.Them(o, "du_an", da.Ten);
            o["so_don_dang_cho_duyet"] = ds.Count;
            if (cuNhat.HasValue)
            {
                o["don_cho_lau_nhat"] = HienThi.ChoTu(cuNhat.Value, b.BayGio);
            }

            return KetQuaCongCu.Ok(o, TheDuAn(b, da.Id.Value, da.Ten, "thanh-vien"));
        }
    }
}
