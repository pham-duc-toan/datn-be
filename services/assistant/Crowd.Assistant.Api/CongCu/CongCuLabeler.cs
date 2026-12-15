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
    /// Cong cu DOC cua labeler (ke hoach chatbot muc 4). Moi cong cu goi dung mot API GET cua dich vu chu bang token nguoi dung, chi giu
    /// cac truong cho phep (khong email, SDT, so CCCD, ma noi bo), toi da 10 dong, tien / ngay da dinh dang san.
    /// </summary>
    public static class CongCuLabeler
    {
        public const int ToiDaDong = 10;

        private static readonly string[] Labeler = new string[] { CrowdRoles.Labeler };
        private static readonly string[] LabelerVaNguoiThue = new string[] { CrowdRoles.Labeler, CrowdRoles.Business };
        private static readonly string[] KhoangThuNhap = new string[] { "hom_nay", "tuan_nay", "thang_nay" };
        private static readonly string[] TrangThaiBaiLam = new string[] { "dang_lam", "da_nop", "het_gio", "da_huy" };

        public static IEnumerable<CongCuDinhNghia> DanhSach()
        {
            yield return new CongCuDinhNghia(
                "xem_so_du",
                "Xem số dư ví của người dùng: labeler xem tiền rút được ngay; người thuê xem tiền trong ví và tiền đang ký quỹ.",
                LabelerVaNguoiThue,
                Array.Empty<ThamSoCongCu>(),
                XemSoDu);

            yield return new CongCuDinhNghia(
                "xem_thu_nhap",
                "Xem labeler kiếm được bao nhiêu tiền trong hôm nay, tuần này hoặc tháng này (tổng và theo nguồn).",
                Labeler,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("khoang", "string", "Khoảng thời gian cần xem.", true) { GiaTri = KhoangThuNhap },
                },
                XemThuNhap);

            yield return new CongCuDinhNghia(
                "xem_don_rut",
                "Xem các lệnh rút tiền của labeler: số tiền, trạng thái, ngày tạo.",
                Labeler,
                Array.Empty<ThamSoCongCu>(),
                XemDonRut);

            yield return new CongCuDinhNghia(
                "xem_bai_lam",
                "Xem các bài làm gần đây của labeler: dự án, trạng thái, kết quả chấm, thưởng.",
                Labeler,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("trang_thai", "string", "Chỉ lấy bài ở trạng thái này (bỏ trống = tất cả).", false)
                    {
                        GiaTri = TrangThaiBaiLam,
                    },
                },
                XemBaiLam);

            yield return new CongCuDinhNghia(
                "xem_cap_do",
                "Xem cấp độ hiện tại của labeler, số bài được duyệt, điểm uy tín và mốc để lên cấp tiếp theo.",
                Labeler,
                Array.Empty<ThamSoCongCu>(),
                XemCapDo);

            yield return new CongCuDinhNghia(
                "tim_du_an",
                "Tìm dự án đang nhận bài trên chợ để labeler làm. Có thể lọc theo từ khoá, thưởng tối thiểu, số câu tối đa.",
                Labeler,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("tu_khoa", "string", "Từ khoá trong tên hoặc mô tả dự án, vd \"ảnh\".", false),
                    new ThamSoCongCu("thuong_toi_thieu", "integer", "Thưởng mỗi bài tối thiểu, tính bằng đồng. CHỈ đặt khi người dùng nêu con số cụ thể; \"thưởng cao\", \"thưởng tốt\" không phải con số thì bỏ trống.", false) { Min = 0, Max = 100000000 },
                    new ThamSoCongCu("so_cau_toi_da", "integer", "Số câu hỏi tối đa của một bài. CHỈ đặt khi người dùng nêu con số cụ thể; \"ít câu\", \"nhanh\" không phải con số thì bỏ trống.", false) { Min = 1, Max = 100000 },
                },
                TimDuAnCho);

            yield return new CongCuDinhNghia(
                "xem_yeu_cau_tham_gia",
                "Xem các đơn xin tham gia dự án riêng tư / cần duyệt mà labeler đã gửi và trạng thái từng đơn.",
                Labeler,
                Array.Empty<ThamSoCongCu>(),
                XemYeuCauThamGia);
        }

        private static List<HanhDongDto> The(BoiCanhCongCu b, string ma, string? tab = null)
        {
            List<HanhDongDto> kq = new List<HanhDongDto>();
            HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, ma, tab);
            if (h != null)
            {
                kq.Add(h);
            }

            return kq;
        }

        private static async Task<KetQuaCongCu> XemSoDu(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/ledger/me/balance", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được số dư.");
            }

            JsonObject o = new JsonObject();
            if (b.Role == CrowdRoles.Business)
            {
                o["so_du_trong_vi"] = HienThi.Tien(JsonDoc.So(g["businessAvailableVnd"]) ?? 0);
                o["dang_ky_quy_cho_du_an"] = HienThi.Tien(JsonDoc.So(g["escrowVnd"]) ?? 0);
            }
            else
            {
                o["so_du_rut_duoc_ngay"] = HienThi.Tien(JsonDoc.So(g["availableVnd"]) ?? 0);
            }

            return KetQuaCongCu.Ok(o, The(b, "vi"));
        }

        private static async Task<KetQuaCongCu> XemThuNhap(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            string khoang = ThamSoDoc.Chuoi(a, "khoang") ?? "thang_nay";
            DateOnly den = b.HomNayVn;
            DateOnly tu;
            string ten;
            if (khoang == "hom_nay")
            {
                tu = den;
                ten = "hôm nay";
            }
            else if (khoang == "tuan_nay")
            {
                tu = den.AddDays(-(((int)den.DayOfWeek + 6) % 7));
                ten = "tuần này (từ thứ hai)";
            }
            else
            {
                tu = new DateOnly(den.Year, den.Month, 1);
                ten = "tháng này";
            }

            string duongDan = "/ledger/me/earnings?groupBy=day&from=" + tu.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + "&to=" + den.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            PhanHoiDichVu ph = await b.GetAsync(duongDan, ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được thu nhập.");
            }

            long soKhoan = 0;
            JsonArray? items = g["items"] as JsonArray;
            if (items != null)
            {
                foreach (JsonNode? n in items)
                {
                    soKhoan += JsonDoc.So(n == null ? null : n["count"]) ?? 0;
                }
            }

            JsonObject? theoNguon = g["byKindVnd"] as JsonObject;
            JsonObject o = new JsonObject
            {
                ["khoang"] = ten + " (" + HienThi.Ngay(new DateTimeOffset(tu.ToDateTime(TimeOnly.MinValue), HienThi.LechVietNam))
                    + " – " + HienThi.Ngay(new DateTimeOffset(den.ToDateTime(TimeOnly.MinValue), HienThi.LechVietNam)) + ")",
                ["tong_thu_nhap"] = HienThi.Tien(JsonDoc.So(g["totalVnd"]) ?? 0),
                ["tu_lam_bai_du_an"] = HienThi.Tien(JsonDoc.So(theoNguon == null ? null : theoNguon["projectReward"]) ?? 0),
                ["tu_cong_link"] = HienThi.Tien(JsonDoc.So(theoNguon == null ? null : theoNguon["gateClick"]) ?? 0),
                ["tu_gioi_thieu_ban_be"] = HienThi.Tien(JsonDoc.So(theoNguon == null ? null : theoNguon["referral"]) ?? 0),
                ["so_khoan_thu_nhap"] = soKhoan,
            };
            return KetQuaCongCu.Ok(o, The(b, "vi", "thu-nhap"));
        }

        private static async Task<KetQuaCongCu> XemDonRut(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/ledger/withdrawals/mine", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonArray? ds = ph.Body as JsonArray;
            if (ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được các lệnh rút.");
            }

            JsonArray items = new JsonArray();
            foreach (JsonNode? n in ds)
            {
                if (items.Count >= ToiDaDong)
                {
                    break;
                }

                if (n == null)
                {
                    continue;
                }

                JsonObject d = new JsonObject
                {
                    ["so_tien"] = HienThi.Tien(JsonDoc.So(n["amountVnd"]) ?? 0),
                    ["trang_thai"] = HienThi.TrangThaiLenhRutVn(JsonDoc.Chuoi(n["state"])),
                };
                DateTimeOffset? ngay = JsonDoc.Ngay(n["createdAt"]);
                JsonDoc.Them(d, "ngay_tao", ngay.HasValue ? HienThi.NgayGio(ngay.Value) : null);
                JsonDoc.Them(d, "ly_do", HienThi.CatChu(JsonDoc.Chuoi(n["failureReason"]), 120));
                items.Add(d);
            }

            JsonObject o = new JsonObject { ["tong_so_lenh"] = ds.Count, ["cac_lenh_gan_day"] = items };
            return KetQuaCongCu.Ok(o, The(b, "vi", "rut-tien"));
        }

        private static async Task<KetQuaCongCu> XemBaiLam(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/tasks/me/attempts", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonArray? ds = ph.Body as JsonArray;
            if (ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được các bài làm.");
            }

            string? loc = null;
            switch (ThamSoDoc.Chuoi(a, "trang_thai"))
            {
                case "dang_lam": loc = "inProgress"; break;
                case "da_nop": loc = "submitted"; break;
                case "het_gio": loc = "expired"; break;
                case "da_huy": loc = "cancelled"; break;
                default: break;
            }

            JsonArray items = new JsonArray();
            int tong = 0;
            foreach (JsonNode? n in ds)
            {
                if (n == null)
                {
                    continue;
                }

                string? state = JsonDoc.Chuoi(n["state"]);
                if (loc != null && !string.Equals(state, loc, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                tong++;
                if (items.Count >= ToiDaDong)
                {
                    continue;
                }

                items.Add(MotBaiLam(n, state));
            }

            JsonObject o = new JsonObject { ["so_bai_phu_hop"] = tong, ["bai_gan_day"] = items };
            return KetQuaCongCu.Ok(o, The(b, "viec_cua_toi"));
        }

        private static JsonObject MotBaiLam(JsonNode n, string? state)
        {
            bool conTon = JsonDoc.Logic(n["projectAvailable"]) != false;
            JsonObject d = new JsonObject
            {
                ["du_an"] = conTon ? (JsonDoc.Chuoi(n["projectName"]) ?? "Dự án") : "Dự án này không còn tồn tại",
                ["trang_thai"] = HienThi.TrangThaiBaiLamVn(state),
                ["da_tra_loi"] = (JsonDoc.So(n["answeredCount"]) ?? 0) + "/" + (JsonDoc.So(n["questionCount"]) ?? 0) + " câu",
            };
            if (string.Equals(state, "submitted", StringComparison.OrdinalIgnoreCase))
            {
                bool? dat = JsonDoc.Logic(n["passed"]);
                d["ket_qua"] = dat == null ? "Chờ chấm" : (dat.Value ? "Đạt" : "Chưa đạt");
                long? khop = JsonDoc.So(n["agreementPercent"]);
                if (khop.HasValue)
                {
                    d["do_giong_dap_an_chuan"] = khop.Value + "% (cần " + (JsonDoc.So(n["passThresholdPercent"]) ?? 0) + "%)";
                }

                bool? duocThuong = JsonDoc.Logic(n["rewarded"]);
                if (dat == true && duocThuong != false)
                {
                    d["thuong"] = HienThi.Tien(JsonDoc.So(n["rewardVnd"]) ?? 0);
                }
                else if (dat == true && duocThuong == false)
                {
                    d["thuong"] = "chưa lọt suất thưởng";
                }
                else if (dat == false && duocThuong == true)
                {
                    d["thuong"] = HienThi.Tien(JsonDoc.So(n["rewardVnd"]) ?? 0) + " (lấp suất trống)";
                }
            }

            DateTimeOffset? nop = JsonDoc.Ngay(n["submittedAt"]);
            JsonDoc.Them(d, "nop_luc", nop.HasValue ? HienThi.NgayGio(nop.Value) : null);
            return d;
        }

        private static async Task<KetQuaCongCu> XemCapDo(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/me/level", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được cấp độ.");
            }

            JsonObject o = new JsonObject
            {
                ["cap_hien_tai"] = JsonDoc.So(g["level"]) ?? 0,
                ["so_bai_duoc_duyet"] = JsonDoc.So(g["approvedCount"]) ?? 0,
                ["diem_uy_tin"] = JsonDoc.So(g["reputation"]) ?? 0,
            };
            JsonObject? tiep = g["nextLevel"] as JsonObject;
            if (tiep == null)
            {
                o["cap_tiep_theo"] = "Đã ở cấp cao nhất.";
            }
            else
            {
                o["cap_tiep_theo"] = new JsonObject
                {
                    ["cap"] = JsonDoc.So(tiep["level"]) ?? 0,
                    ["can_so_bai_duoc_duyet"] = JsonDoc.So(tiep["minApproved"]) ?? 0,
                    ["can_diem_uy_tin"] = JsonDoc.So(tiep["minReputation"]) ?? 0,
                };
            }

            return KetQuaCongCu.Ok(o, The(b, "cap_do"));
        }

        private static async Task<KetQuaCongCu> TimDuAnCho(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            string? tuKhoa = ThamSoDoc.Chuoi(a, "tu_khoa");
            long? thuong = ThamSoDoc.So(a, "thuong_toi_thieu");
            long? soCau = ThamSoDoc.So(a, "so_cau_toi_da");

            // Nguoi dung khong nhac con so nao ("thuong cao", "it cau") thi bo loc so: model nho hay tu bia (vd thuong_toi_thieu = 500000)
            // roi ket luan sai "chua co du an nao". Chi bo khi biet cau hoi; khong biet (null) thi giu nguyen tham so.
            bool boLocTuBia = false;
            if (b.CauHoi != null && !CoChuSo(b.CauHoi))
            {
                boLocTuBia = thuong.HasValue || soCau.HasValue;
                thuong = null;
                soCau = null;
            }

            PhanHoiDichVu ph = await b.GetAsync(DuongDanTim(tuKhoa, thuong, soCau), ct);

            // Loc theo thuong / so cau ma khong co ket qua: tim lai KHONG loc (giu tu khoa) de khong tra "chua co du an nao" khi cho van con du an.
            // Chon cach nay (thay vi chi goi y model goi lai) vi tiet kiem mot vong goi model tren may yeu va khong de model tu bia loc lan nua.
            string? luuY = null;
            bool coLoc = thuong.HasValue || soCau.HasValue;
            JsonObject? gDau = ph.Ok ? ph.Body as JsonObject : null;
            JsonArray? dsDau = gDau == null ? null : gDau["items"] as JsonArray;
            if (coLoc && dsDau != null && dsDau.Count == 0)
            {
                ph = await b.GetAsync(DuongDanTim(tuKhoa, null, null), ct);
                luuY = MoTaLoc(thuong, soCau);
            }

            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            JsonArray? ds = g == null ? null : g["items"] as JsonArray;
            if (g == null || ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được kết quả tìm dự án.");
            }

            JsonArray items = new JsonArray();
            List<HanhDongDto> the = new List<HanhDongDto>();
            foreach (JsonNode? n in ds)
            {
                if (n == null || items.Count >= ToiDaDong)
                {
                    continue;
                }

                string ten = JsonDoc.Chuoi(n["name"]) ?? "Dự án";
                JsonObject d = new JsonObject
                {
                    ["ten"] = ten,
                    ["loai_du_lieu"] = HienThi.LoaiDuLieuVn(JsonDoc.Chuoi(n["modality"])),
                    ["thuong_moi_bai"] = HienThi.Tien(JsonDoc.So(n["rewardVnd"]) ?? 0),
                    ["so_cau_moi_bai"] = JsonDoc.So(n["questionCount"]) ?? 0,
                    ["so_suat"] = JsonDoc.So(n["slots"]) ?? 0,
                };
                DateTimeOffset? han = JsonDoc.Ngay(n["deadline"]);
                JsonDoc.Them(d, "han_chot", han.HasValue ? HienThi.Ngay(han.Value) : null);
                items.Add(d);

                Guid id;
                string? idChu = JsonDoc.Chuoi(n["id"]);
                if (the.Count < TheHanhDong.ToiDa && idChu != null && Guid.TryParse(idChu, out id))
                {
                    HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, "chi_tiet_cho", null, id, "Xem " + HienThi.CatChu(ten, 45));
                    if (h != null)
                    {
                        the.Add(h);
                    }
                }
            }

            JsonObject o = new JsonObject();
            if (luuY != null && items.Count > 0)
            {
                o["luu_y"] = "Không có dự án nào " + luuY + ". Danh sách dưới đây là các dự án đang nhận bài KHÔNG áp bộ lọc đó; hãy nói rõ điều này với người dùng.";
            }
            else if (boLocTuBia)
            {
                o["luu_y"] = "Người dùng không nêu con số lọc nào nên hệ thống đã bỏ lọc thưởng / số câu. Đừng nhắc bất kỳ mức thưởng hay số câu lọc nào; chỉ nêu thưởng của từng dự án như bên dưới.";
            }

            o["tong_so_du_an_phu_hop"] = JsonDoc.So(g["total"]) ?? items.Count;
            o["du_an"] = items;
            return KetQuaCongCu.Ok(o, the);
        }

        private static bool CoChuSo(string s)
        {
            foreach (char c in s)
            {
                if (char.IsDigit(c))
                {
                    return true;
                }
            }

            return false;
        }

        private static string DuongDanTim(string? tuKhoa, long? thuong, long? soCau)
        {
            string duongDan = "/projects/search?pageSize=" + ToiDaDong;
            if (!string.IsNullOrEmpty(tuKhoa))
            {
                duongDan += "&q=" + Uri.EscapeDataString(tuKhoa);
            }

            if (thuong.HasValue)
            {
                duongDan += "&minReward=" + thuong.Value.ToString(CultureInfo.InvariantCulture);
            }

            if (soCau.HasValue)
            {
                duongDan += "&maxQuestions=" + soCau.Value.ToString(CultureInfo.InvariantCulture);
            }

            return duongDan;
        }

        private static string MoTaLoc(long? thuong, long? soCau)
        {
            List<string> phan = new List<string>();
            if (thuong.HasValue)
            {
                phan.Add("thưởng từ " + HienThi.Tien(thuong.Value) + " mỗi bài");
            }

            if (soCau.HasValue)
            {
                phan.Add("tối đa " + soCau.Value.ToString(CultureInfo.InvariantCulture) + " câu mỗi bài");
            }

            return "có " + string.Join(" và ", phan);
        }

        private static async Task<KetQuaCongCu> XemYeuCauThamGia(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/projects/join-requests/mine", ct);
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

            JsonArray items = new JsonArray();
            foreach (JsonNode? n in ds)
            {
                if (n == null || items.Count >= ToiDaDong)
                {
                    continue;
                }

                JsonObject d = new JsonObject
                {
                    ["du_an"] = JsonDoc.Chuoi(n["projectName"]) ?? "Dự án",
                    ["trang_thai"] = HienThi.TrangThaiDonThamGiaVn(JsonDoc.Chuoi(n["status"])),
                };
                DateTimeOffset? gui = JsonDoc.Ngay(n["createdAt"]);
                JsonDoc.Them(d, "gui_luc", gui.HasValue ? HienThi.NgayGio(gui.Value) : null);
                JsonDoc.Them(d, "ly_do_tu_choi", HienThi.CatChu(JsonDoc.Chuoi(n["rejectReason"]), 120));
                items.Add(d);
            }

            JsonObject o = new JsonObject { ["tong_so_don"] = ds.Count, ["cac_don"] = items };
            return KetQuaCongCu.Ok(o, The(b, "viec_cua_toi"));
        }
    }
}
