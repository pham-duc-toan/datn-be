using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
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
    /// Cong cu DOC cua admin (ke hoach chatbot muc 4). Chi tra SO DEM + THOI GIAN CHO LAU NHAT, khong tra danh sach nguoi (du lieu ca nhan
    /// nam o man duyet). Loi le theo luat "admin noi ngon ngu nghiep vu": khong ten dich vu / khoa cai dat tho / JSON.
    /// </summary>
    public static class CongCuAdmin
    {
        private const string NhomKyThuat = "Kỹ thuật";
        private const int ToiDaTrang = 100;

        private static readonly string[] Admin = new string[] { CrowdRoles.Admin };

        public static IEnumerable<CongCuDinhNghia> DanhSach()
        {
            yield return new CongCuDinhNghia(
                "xem_tong_quan",
                "Xem số liệu tổng quan của nền tảng trong 30 ngày gần nhất: người dùng mới, dự án, bài làm, tiền nạp, tiền rút, gian lận.",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemTongQuan);

            yield return new CongCuDinhNghia(
                "xem_du_an_cho_duyet",
                "Đếm dự án đang chờ admin duyệt và dự án chờ lâu nhất.",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemDuAnChoDuyet);

            yield return new CongCuDinhNghia(
                "xem_rut_tien_cho_duyet",
                "Đếm lệnh rút tiền chờ duyệt (số lệnh, tổng tiền, lệnh chờ lâu nhất) và số lệnh đã duyệt đang chờ chuyển khoản.",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemRutTienChoDuyet);

            yield return new CongCuDinhNghia(
                "xem_xac_minh_cho_duyet",
                "Đếm hồ sơ xác minh danh tính đang chờ duyệt và hồ sơ chờ lâu nhất.",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemXacMinhChoDuyet);

            yield return new CongCuDinhNghia(
                "xem_nap_tien_cho_xu_ly",
                "Đếm lệnh nạp tiền bằng chuyển khoản đang chờ đối chiếu sao kê (số lệnh, tổng tiền, lệnh chờ lâu nhất).",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemNapTienChoXuLy);

            yield return new CongCuDinhNghia(
                "xem_cai_dat",
                "Xem các thông số trong Cài đặt hệ thống: tên, giá trị hiện tại, đơn vị, khoảng cho phép, lần đổi gần nhất. Không truyền gì thì liệt kê các nhóm. Truyền lich_su=true để xem các lần đổi của MỘT thông số.",
                Admin,
                new ThamSoCongCu[]
                {
                    new ThamSoCongCu("nhom", "string", "Tên nhóm thông số, vd Phí và tiền, Cổng link, Chất lượng.", false),
                    new ThamSoCongCu("ten", "string", "Một phần tên thông số cần tìm.", false),
                    new ThamSoCongCu("lich_su", "boolean", "true = xem các lần đổi gần đây của thông số (cần ten để chọn đúng một thông số).", false),
                },
                XemCaiDat);

            yield return new CongCuDinhNghia(
                "xem_doi_soat",
                "Xem sổ tiền của nền tảng có khớp với tiền thật không (kết quả đối soát gần nhất).",
                Admin,
                Array.Empty<ThamSoCongCu>(),
                XemDoiSoat);
        }

        private static List<HanhDongDto> The(BoiCanhCongCu b, params string[] ma)
        {
            List<HanhDongDto> kq = new List<HanhDongDto>();
            foreach (string m in ma)
            {
                HanhDongDto? h = TheHanhDong.TheTrang(b.Vai, m);
                if (h != null)
                {
                    kq.Add(h);
                }
            }

            return kq;
        }

        private static async Task<KetQuaCongCu> XemTongQuan(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/admin/stats/overview", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được số liệu tổng quan.");
            }

            JsonObject o = new JsonObject();
            string? tu = JsonDoc.Chuoi(g["from"]);
            string? den = JsonDoc.Chuoi(g["to"]);
            if (tu != null && den != null)
            {
                o["khoang"] = "từ " + NgayIso(tu) + " đến " + NgayIso(den);
            }

            string? toiNgay = JsonDoc.Chuoi(g["aggregatedThrough"]);
            JsonDoc.Them(o, "so_lieu_tinh_toi_het_ngay", toiNgay == null ? null : NgayIso(toiNgay));
            o["nguoi_dung_moi"] = JsonDoc.So(g["newUsers"]) ?? 0;
            o["nguoi_duoc_xac_minh_danh_tinh"] = JsonDoc.So(g["identitiesVerified"]) ?? 0;
            o["du_an_duoc_dang"] = JsonDoc.So(g["projectsPublished"]) ?? 0;
            o["du_an_cham_xong"] = JsonDoc.So(g["projectsGraded"]) ?? 0;
            o["du_an_hoan_thanh"] = JsonDoc.So(g["projectsCompleted"]) ?? 0;
            o["bai_lam_da_nop"] = JsonDoc.So(g["attemptsSubmitted"]) ?? 0;
            o["tien_nap"] = HienThi.Tien(JsonDoc.So(g["depositsVnd"]) ?? 0);
            o["tien_tra_cho_nguoi_lam"] = HienThi.Tien(JsonDoc.So(g["labelerPayoutsVnd"]) ?? 0);
            o["tien_rut"] = HienThi.Tien(JsonDoc.So(g["withdrawalsVnd"]) ?? 0);
            o["tai_khoan_bi_khoa"] = JsonDoc.So(g["accountsBlocked"]) ?? 0;
            o["gian_lan_da_xac_nhan"] = JsonDoc.So(g["fraudCasesConfirmed"]) ?? 0;
            long thieu = JsonDoc.So(g["missingDays"]) ?? 0;
            if (thieu > 0)
            {
                o["so_ngay_chua_tong_hop"] = thieu;
            }

            return KetQuaCongCu.Ok(o, The(b, "tong_quan"));
        }

        private static string NgayIso(string iso)
        {
            DateTimeOffset t;
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t))
            {
                return t.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            }

            return iso;
        }

        // ---------------------------------------------------------------- hang cho duyet

        /// <summary>Ket qua dem mot hang cho: tong so, thoi diem cu nhat, tong tien (chi khi da doc het).</summary>
        private sealed class HangCho
        {
            public int Tong { get; set; }

            public DateTimeOffset? CuNhat { get; set; }

            public long? TongTien { get; set; }
        }

        /// <summary>
        /// Doc hang cho phan trang (moi nhat truoc). Doc 1 trang 100: du het thi tinh cu nhat + tong tien ngay; neu nhieu hon thi lay them
        /// 1 dong cuoi (trang = tong) de biet dong cu nhat, bo tong tien (khong doc het hang cho tren duong request).
        /// </summary>
        private static async Task<KetQuaCongCu?> DocHangChoAsync(
            BoiCanhCongCu b, string duongDanGoc, Func<JsonNode, DateTimeOffset?> layNgay, Func<JsonNode, long?>? layTien, Action<HangCho> ghi, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync(duongDanGoc + "&pageSize=" + ToiDaTrang + "&page=1", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            JsonArray? ds = g == null ? null : g["items"] as JsonArray;
            if (g == null || ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được hàng chờ.");
            }

            HangCho kq = new HangCho { Tong = (int)(JsonDoc.So(g["total"]) ?? ds.Count) };
            long tien = 0;
            bool duTien = layTien != null;
            foreach (JsonNode? n in ds)
            {
                if (n == null)
                {
                    continue;
                }

                DateTimeOffset? t = layNgay(n);
                if (t.HasValue && (!kq.CuNhat.HasValue || t.Value < kq.CuNhat.Value))
                {
                    kq.CuNhat = t;
                }

                if (layTien != null)
                {
                    long? m = layTien(n);
                    if (m.HasValue)
                    {
                        tien += m.Value;
                    }
                }
            }

            if (kq.Tong > ds.Count)
            {
                PhanHoiDichVu cuoi = await b.GetAsync(duongDanGoc + "&pageSize=1&page=" + kq.Tong, ct);
                JsonObject? cuoiGoc = cuoi.Ok ? cuoi.Body as JsonObject : null;
                JsonArray? dong = cuoiGoc == null ? null : cuoiGoc["items"] as JsonArray;
                if (dong != null && dong.Count > 0 && dong[0] != null)
                {
                    DateTimeOffset? t = layNgay(dong[0]!);
                    if (t.HasValue)
                    {
                        kq.CuNhat = t;
                    }
                }

                duTien = false;
            }

            if (duTien)
            {
                kq.TongTien = tien;
            }

            ghi(kq);
            return null;
        }

        private static void GhiHangCho(JsonObject o, HangCho h, string tenDem, DateTimeOffset bayGio)
        {
            o[tenDem] = h.Tong;
            if (h.CuNhat.HasValue && h.Tong > 0)
            {
                o["cho_lau_nhat"] = HienThi.ChoTu(h.CuNhat.Value, bayGio);
            }
        }

        private static async Task<KetQuaCongCu> XemDuAnChoDuyet(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/projects/pending-approval", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonArray? ds = ph.Body as JsonArray;
            if (ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được danh sách dự án chờ duyệt.");
            }

            // Moc cho = luc dự án chuyển sang "Chờ admin duyệt" (cap nhat gan nhat cua du an khi dang cho duyet).
            DateTimeOffset? cuNhat = null;
            foreach (JsonNode? n in ds)
            {
                DateTimeOffset? t = JsonDoc.Ngay(n == null ? null : n["updatedAt"]);
                if (t.HasValue && (!cuNhat.HasValue || t.Value < cuNhat.Value))
                {
                    cuNhat = t;
                }
            }

            JsonObject o = new JsonObject { ["so_du_an_cho_duyet"] = ds.Count };
            if (cuNhat.HasValue && ds.Count > 0)
            {
                o["cho_lau_nhat"] = HienThi.ChoTu(cuNhat.Value, b.BayGio);
            }

            return KetQuaCongCu.Ok(o, The(b, "du_an_cho_duyet"));
        }

        private static async Task<KetQuaCongCu> XemRutTienChoDuyet(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            HangCho? cho = null;
            KetQuaCongCu? loi = await DocHangChoAsync(
                b,
                "/ledger/admin/withdrawals?state=pendingApproval",
                n => JsonDoc.Ngay(n["createdAt"]),
                n => JsonDoc.So(n["amountVnd"]),
                h => cho = h,
                ct);
            if (loi != null)
            {
                return loi;
            }

            HangCho? daDuyet = null;
            loi = await DocHangChoAsync(
                b,
                "/ledger/admin/withdrawals?state=requested",
                n => JsonDoc.Ngay(n["reviewedAt"]) ?? JsonDoc.Ngay(n["createdAt"]),
                null,
                h => daDuyet = h,
                ct);
            if (loi != null)
            {
                return loi;
            }

            JsonObject o = new JsonObject();
            GhiHangCho(o, cho!, "so_lenh_cho_duyet", b.BayGio);
            if (cho!.TongTien.HasValue)
            {
                o["tong_tien_cho_duyet"] = HienThi.Tien(cho.TongTien.Value);
            }

            JsonObject duyet = new JsonObject();
            GhiHangCho(duyet, daDuyet!, "so_lenh", b.BayGio);
            o["da_duyet_cho_chuyen_khoan"] = duyet;

            List<HanhDongDto> the = The(b, "rut_tien");
            if (daDuyet!.Tong > 0)
            {
                the.AddRange(The(b, "chi_tien"));
            }

            return KetQuaCongCu.Ok(o, the);
        }

        private static async Task<KetQuaCongCu> XemXacMinhChoDuyet(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            HangCho? cho = null;
            KetQuaCongCu? loi = await DocHangChoAsync(
                b,
                "/users/admin/identity-verifications?status=submitted",
                n => JsonDoc.Ngay(n["verification"] == null ? null : n["verification"]!["submittedAt"]),
                null,
                h => cho = h,
                ct);
            if (loi != null)
            {
                return loi;
            }

            JsonObject o = new JsonObject();
            GhiHangCho(o, cho!, "so_ho_so_cho_duyet", b.BayGio);
            return KetQuaCongCu.Ok(o, The(b, "xac_minh"));
        }

        private static async Task<KetQuaCongCu> XemNapTienChoXuLy(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            HangCho? cho = null;
            KetQuaCongCu? loi = await DocHangChoAsync(
                b,
                "/payments/admin/deposits?status=awaitingApproval",
                n => JsonDoc.Ngay(n["transferredAt"]) ?? JsonDoc.Ngay(n["createdAt"]),
                n => JsonDoc.So(n["amountVnd"]),
                h => cho = h,
                ct);
            if (loi != null)
            {
                return loi;
            }

            JsonObject o = new JsonObject();
            GhiHangCho(o, cho!, "so_lenh_nap_cho_doi_chieu", b.BayGio);
            if (cho!.TongTien.HasValue)
            {
                o["tong_tien"] = HienThi.Tien(cho.TongTien.Value);
            }

            return KetQuaCongCu.Ok(o, The(b, "nap_tien"));
        }

        // ---------------------------------------------------------------- cai dat

        private static async Task<KetQuaCongCu> XemCaiDat(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/admin/settings", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonArray? ds = ph.Body as JsonArray;
            if (ds == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được cài đặt.");
            }

            string nhom = HienThi.BoDau(ThamSoDoc.Chuoi(a, "nhom"));
            string ten = HienThi.BoDau(ThamSoDoc.Chuoi(a, "ten"));
            bool lichSu = ThamSoDoc.Dung(a, "lich_su");

            if (nhom.Length == 0 && ten.Length == 0)
            {
                return LietKeNhom(b, ds);
            }

            List<JsonNode> khop = new List<JsonNode>();
            foreach (JsonNode? n in ds)
            {
                if (n == null)
                {
                    continue;
                }

                string tenNhom = JsonDoc.Chuoi(n["group"]) ?? string.Empty;
                // Nhom "Kỹ thuật" chi hien khi duoc hoi dich danh (cai dat van hanh nghiep vu la phan chinh).
                if (nhom.Length == 0 && string.Equals(tenNhom, NhomKyThuat, StringComparison.Ordinal))
                {
                    continue;
                }

                if (nhom.Length > 0 && !HienThi.BoDau(tenNhom).Contains(nhom, StringComparison.Ordinal))
                {
                    continue;
                }

                if (ten.Length > 0 && !HienThi.BoDau(JsonDoc.Chuoi(n["name"])).Contains(ten, StringComparison.Ordinal))
                {
                    continue;
                }

                khop.Add(n);
            }

            if (khop.Count == 0)
            {
                return KetQuaCongCu.Chu("Không thấy thông số nào khớp. Hãy gọi lại không kèm điều kiện để xem các nhóm có sẵn.", The(b, "cai_dat"));
            }

            JsonArray items = new JsonArray();
            foreach (JsonNode n in khop)
            {
                if (items.Count >= CongCuLabeler.ToiDaDong)
                {
                    break;
                }

                items.Add(MotThongSo(n));
            }

            JsonObject o = new JsonObject { ["so_thong_so_khop"] = khop.Count, ["thong_so"] = items };
            if (lichSu && khop.Count == 1)
            {
                JsonNode? hist = await LichSuAsync(b, khop[0], ct);
                if (hist != null)
                {
                    o["cac_lan_doi_gan_day"] = hist;
                }
            }
            else if (lichSu)
            {
                o["luu_y"] = "Cần chỉ rõ MỘT thông số (qua ten) mới xem được lịch sử đổi.";
            }

            return KetQuaCongCu.Ok(o, The(b, "cai_dat"));
        }

        private static KetQuaCongCu LietKeNhom(BoiCanhCongCu b, JsonArray ds)
        {
            Dictionary<string, int> dem = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> thuTu = new List<string>();
            foreach (JsonNode? n in ds)
            {
                string? nhom = JsonDoc.Chuoi(n == null ? null : n["group"]);
                if (nhom == null)
                {
                    continue;
                }

                int c;
                if (!dem.TryGetValue(nhom, out c))
                {
                    thuTu.Add(nhom);
                }

                dem[nhom] = c + 1;
            }

            JsonArray nhomDs = new JsonArray();
            foreach (string t in thuTu)
            {
                nhomDs.Add(new JsonObject { ["nhom"] = t, ["so_thong_so"] = dem[t] });
            }

            JsonObject o = new JsonObject
            {
                ["cac_nhom_thong_so"] = nhomDs,
                ["goi_y"] = "Gọi lại với nhom hoặc ten để xem chi tiết từng thông số.",
            };
            return KetQuaCongCu.Ok(o, The(b, "cai_dat"));
        }

        private static JsonObject MotThongSo(JsonNode n)
        {
            string? kieu = JsonDoc.Chuoi(n["type"]);
            string? donVi = JsonDoc.Chuoi(n["unit"]);
            JsonObject d = new JsonObject
            {
                ["ten"] = JsonDoc.Chuoi(n["name"]) ?? string.Empty,
                ["nhom"] = JsonDoc.Chuoi(n["group"]) ?? string.Empty,
                ["gia_tri_hien_tai"] = GiaTri(n["value"], kieu, donVi),
            };
            JsonNode? min = n["min"];
            JsonNode? max = n["max"];
            if (JsonDoc.Chuoi(min) != null && JsonDoc.Chuoi(max) != null)
            {
                d["khoang_cho_phep"] = GiaTri(min, kieu, donVi) + " đến " + GiaTri(max, kieu, donVi);
            }

            JsonDoc.Them(d, "y_nghia", HienThi.CatChu(JsonDoc.Chuoi(n["description"]), 220));
            DateTimeOffset? doi = JsonDoc.Ngay(n["updatedAt"]);
            if (doi.HasValue)
            {
                d["doi_gan_nhat"] = HienThi.NgayGio(doi.Value);
            }

            return d;
        }

        private static async Task<JsonNode?> LichSuAsync(BoiCanhCongCu b, JsonNode thongSo, CancellationToken ct)
        {
            string? khoa = JsonDoc.Chuoi(thongSo["key"]);
            if (khoa == null)
            {
                return null;
            }

            PhanHoiDichVu ph = await b.GetAsync("/admin/settings/" + Uri.EscapeDataString(khoa) + "/history", ct);
            JsonArray? ds = ph.Ok ? ph.Body as JsonArray : null;
            if (ds == null)
            {
                return null;
            }

            string? kieu = JsonDoc.Chuoi(thongSo["type"]);
            string? donVi = JsonDoc.Chuoi(thongSo["unit"]);
            JsonArray kq = new JsonArray();
            foreach (JsonNode? n in ds)
            {
                if (n == null || kq.Count >= 5)
                {
                    continue;
                }

                JsonObject d = new JsonObject
                {
                    ["tu"] = GiaTri(n["oldValue"], kieu, donVi),
                    ["thanh"] = GiaTri(n["newValue"], kieu, donVi),
                };
                DateTimeOffset? luc = JsonDoc.Ngay(n["changedAt"]);
                JsonDoc.Them(d, "luc", luc.HasValue ? HienThi.NgayGio(luc.Value) : null);
                JsonDoc.Them(d, "ly_do", HienThi.CatChu(JsonDoc.Chuoi(n["reason"]), 100));
                kq.Add(d);
            }

            return kq;
        }

        /// <summary>Gia tri thong so dinh dang san: Bat / Tat, thoi luong ("1 giờ 30 phút"), tien, so kem don vi.</summary>
        public static string GiaTri(JsonNode? v, string? kieu, string? donVi)
        {
            if (v == null)
            {
                return "chưa đặt";
            }

            bool? logic = JsonDoc.Logic(v);
            if (logic.HasValue)
            {
                return logic.Value ? "Bật" : "Tắt";
            }

            JsonArray? mang = v as JsonArray;
            if (mang != null)
            {
                List<string> phan = new List<string>();
                foreach (JsonNode? p in mang)
                {
                    phan.Add(JsonDoc.Chuoi(p) ?? string.Empty);
                }

                return HienThi.CatChu(string.Join(", ", phan), 100);
            }

            string? tho = JsonDoc.Chuoi(v);
            if (tho == null)
            {
                return "chưa đặt";
            }

            long so;
            if (kieu == "durationSeconds" && long.TryParse(tho, NumberStyles.Integer, CultureInfo.InvariantCulture, out so))
            {
                return ThoiLuong(so);
            }

            if (donVi == "đồng" && long.TryParse(tho, NumberStyles.Integer, CultureInfo.InvariantCulture, out so))
            {
                return HienThi.Tien(so);
            }

            string chu = HienThi.CatChu(tho, 100);
            return string.IsNullOrEmpty(donVi) ? chu : chu + " " + donVi;
        }

        /// <summary>3600 → "1 giờ"; 5400 → "1 giờ 30 phút"; 90 → "1 phút 30 giây"; 45 → "45 giây".</summary>
        public static string ThoiLuong(long giay)
        {
            if (giay < 60)
            {
                return giay + " giây";
            }

            List<string> phan = new List<string>();
            long ngay = giay / 86400;
            long gio = (giay % 86400) / 3600;
            long phut = (giay % 3600) / 60;
            long giayLe = giay % 60;
            if (ngay > 0)
            {
                phan.Add(ngay + " ngày");
            }

            if (gio > 0)
            {
                phan.Add(gio + " giờ");
            }

            if (phut > 0)
            {
                phan.Add(phut + " phút");
            }

            if (giayLe > 0 && ngay == 0 && gio == 0)
            {
                phan.Add(giayLe + " giây");
            }

            return string.Join(" ", phan);
        }

        // ---------------------------------------------------------------- doi soat

        private static async Task<KetQuaCongCu> XemDoiSoat(BoiCanhCongCu b, JsonObject a, CancellationToken ct)
        {
            PhanHoiDichVu ph = await b.GetAsync("/ledger/admin/reconciliation", ct);
            KetQuaCongCu? loi = JsonDoc.LoiPhanHoi(ph);
            if (loi != null)
            {
                return loi;
            }

            JsonObject? g = ph.Body as JsonObject;
            if (g == null)
            {
                return KetQuaCongCu.LoiDichVu("Không đọc được kết quả đối soát.");
            }

            string tinhTrang;
            switch (JsonDoc.Chuoi(g["status"]))
            {
                case "khop": tinhTrang = "Sổ tiền khớp với tiền thật"; break;
                case "lech": tinhTrang = "Có chênh lệch — cần xử lý ngay"; break;
                case "loi": tinhTrang = "Chưa đối soát được ngày gần nhất"; break;
                case "chua_doi_soat": tinhTrang = "Chưa chạy đối soát"; break;
                default: tinhTrang = "Chưa rõ (kho đối soát chưa sẵn sàng)"; break;
            }

            JsonObject o = new JsonObject { ["tinh_trang"] = tinhTrang };
            string? ngayDong = JsonDoc.Chuoi(g["lastClosedDay"]);
            JsonDoc.Them(o, "ngay_doi_soat_gan_nhat", ngayDong == null ? null : NgayIso(ngayDong));
            int soNgayLech = 0;
            JsonArray? cacNgay = g["days"] as JsonArray;
            if (cacNgay != null)
            {
                foreach (JsonNode? d in cacNgay)
                {
                    if (d != null && JsonDoc.Chuoi(d["status"]) == "lech")
                    {
                        soNgayLech++;
                    }
                }
            }

            o["so_ngay_lech_gan_day"] = soNgayLech;
            JsonObject? kiemToan = g["lastFullCheck"] as JsonObject;
            if (kiemToan != null)
            {
                JsonDoc.Them(o, "kiem_tra_toan_bo_gan_nhat", JsonDoc.Chuoi(kiemToan["summary"]));
            }

            JsonObject? treo = g["stuck"] as JsonObject;
            if (treo != null)
            {
                JsonDoc.Them(o, "tien_nam_treo", JsonDoc.Chuoi(treo["summary"]));
            }

            return KetQuaCongCu.Ok(o);
        }
    }
}
