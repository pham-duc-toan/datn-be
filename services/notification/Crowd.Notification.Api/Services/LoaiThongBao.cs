using System;
using System.Collections.Generic;
using System.Globalization;
using Crowd.Notification.Api.Entities;

namespace Crowd.Notification.Api.Services
{
    /// <summary>
    /// Danh muc loai thong bao. Trong ung dung luon co; EMAIL theo tuy chon nguoi dung, tru loai
    /// BAT BUOC (anh huong tai khoan / tien da ra khoi vi) — nguoi dung khong tat duoc.
    /// Loai ban nhieu (moi khoan treo giai phong, moi luot vuot link) mac dinh TAT email.
    /// </summary>
    public sealed class LoaiThongBao
    {
        public const string TaiKhoan = "tai_khoan";
        public const string RutTien = "rut_tien";
        public const string NapTien = "nap_tien";
        public const string DuAn = "du_an";
        public const string KetQuaBai = "ket_qua_bai";
        public const string TienKhaDung = "tien_kha_dung";
        public const string HeThong = "he_thong";
        public const string CapDo = "cap_do";
        public const string ThanhVien = "thanh_vien";
        public const string DonThamGia = "don_tham_gia";
        public const string BaoMat = "bao_mat";
        public const string XacMinhDanhTinh = "xac_minh_danh_tinh";
        public const string LoiMoi = "loi_moi_du_an";
        public const string DuAnDaThich = "du_an_da_thich";

        public static readonly IReadOnlyList<LoaiThongBao> TatCa = new List<LoaiThongBao>
        {
            new LoaiThongBao(TaiKhoan, "Khoá / mở khoá tài khoản, trừ uy tín do vi phạm", true, true, false),
            new LoaiThongBao(RutTien, "Kết quả rút tiền", true, true, false),
            new LoaiThongBao(NapTien, "Nạp tiền thành công", false, true, false),
            new LoaiThongBao(DuAn, "Trạng thái dự án (duyệt, ký quỹ, hoàn tiền)", false, true, false),
            new LoaiThongBao(KetQuaBai, "Kết quả chấm bài làm", false, true, false),
            new LoaiThongBao(TienKhaDung, "Tiền thưởng / doanh thu vào số dư khả dụng", false, false, true),
            new LoaiThongBao(HeThong, "Thông báo từ quản trị viên", false, true, false),
            new LoaiThongBao(CapDo, "Cấp độ và huy hiệu", false, false, false),
            new LoaiThongBao(ThanhVien, "Được thêm vào dự án / kết quả đơn xin tham gia", false, true, false),
            new LoaiThongBao(DonThamGia, "Đơn xin tham gia dự án mới (chủ dự án)", false, false, false),
            new LoaiThongBao(BaoMat, "Bảo mật tài khoản (bật / tắt xác thực hai lớp)", true, true, false),
            new LoaiThongBao(XacMinhDanhTinh, "Kết quả xác minh danh tính", false, true, false),
            new LoaiThongBao(LoiMoi, "Lời mời tham gia dự án", false, true, false),
            new LoaiThongBao(DuAnDaThich, "Dự án đã thích sắp hết hạn", false, false, false),
        };

        private LoaiThongBao(string ma, string ten, bool batBuoc, bool macDinhEmail, bool gop)
        {
            Ma = ma;
            Ten = ten;
            BatBuoc = batBuoc;
            MacDinhEmail = macDinhEmail;
            Gop = gop;
        }

        public string Ma { get; }

        public string Ten { get; }

        /// <summary>Email luon gui, khong tat duoc.</summary>
        public bool BatBuoc { get; }

        public bool MacDinhEmail { get; }

        /// <summary>
        /// Loai ban nhieu (moi khoan treo — voi sharer la MOI LUOT CLICK): su kien moi
        /// CONG DON vao thong bao cung loai con chua doc, khong tao dong moi (xem ThongBaoWriter.GhiGopAsync).
        /// </summary>
        public bool Gop { get; }

        public static LoaiThongBao? Tim(string ma)
        {
            foreach (LoaiThongBao l in TatCa)
            {
                if (string.Equals(l.Ma, ma, StringComparison.Ordinal))
                {
                    return l;
                }
            }

            return null;
        }

        /// <summary>Co gui email cho loai nay khong, xet tuy chon rieng cua nguoi dung (null = chua dat).</summary>
        public bool GuiEmail(bool? tuyChonNguoiDung)
        {
            if (BatBuoc)
            {
                return true;
            }

            return tuyChonNguoiDung.HasValue ? tuyChonNguoiDung.Value : MacDinhEmail;
        }
    }

    /// <summary>
    /// Noi dung tung thong bao — ham THUAN (test duoc, khong cham DB). Tieng Viet co dau: day la
    /// chu nguoi dung doc tren man hinh / trong email. Moi ham kem ban tieng Anh (.En, FC-08).
    /// </summary>
    public static class NoiDungThongBao
    {
        public static string Tien(long vnd)
        {
            return vnd.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";
        }

        private static string TienEn(long vnd)
        {
            return vnd.ToString("#,##0", CultureInfo.InvariantCulture) + " VND";
        }

        public static NoiDung TaiKhoanBiKhoa(string? lyDo)
        {
            bool coLyDo = !string.IsNullOrWhiteSpace(lyDo);
            return new NoiDung("Tài khoản bị khoá",
                coLyDo ? "Tài khoản của bạn đã bị khoá. Lý do: " + lyDo + "." : "Tài khoản của bạn đã bị quản trị viên khoá.",
                null)
                .En("Account locked", coLyDo ? "Your account has been locked. Reason: " + lyDo + "." : "Your account has been locked by an administrator.");
        }

        public static NoiDung TaiKhoanMoKhoa()
        {
            return new NoiDung("Tài khoản đã được mở khoá", "Bạn có thể đăng nhập và tiếp tục sử dụng hệ thống.", null)
                .En("Account unlocked", "You can sign in and continue using the platform.");
        }

        public static NoiDung NapTienThanhCong(long vnd)
        {
            return new NoiDung("Nạp tiền thành công", "Đã cộng " + Tien(vnd) + " vào ví người thuê.", "/ledger/me")
                .En("Deposit successful", TienEn(vnd) + " has been added to your business wallet.");
        }

        public static NoiDung DuAnDangChay(Guid projectId)
        {
            return new NoiDung("Dự án đã được duyệt", "Dự án đã được duyệt và đang chạy — labeler bắt đầu làm bài.", "/projects/" + projectId)
                .En("Project approved", "Your project has been approved and is running — labelers can now start their attempts.");
        }

        public static NoiDung DuAnThieuKyQuy(Guid projectId, string lyDo)
        {
            return new NoiDung("Dự án chưa publish được", lyDo, "/projects/" + projectId)
                .En("Project could not be published", lyDo);
        }

        public static NoiDung DuAnBiHuy(Guid projectId, string? lyDo)
        {
            bool coLyDo = !string.IsNullOrWhiteSpace(lyDo);
            return new NoiDung("Dự án đã huỷ",
                coLyDo ? "Dự án đã bị huỷ. Lý do: " + lyDo + "." : "Dự án đã bị huỷ.",
                "/projects/" + projectId)
                .En("Project cancelled", coLyDo ? "The project has been cancelled. Reason: " + lyDo + "." : "The project has been cancelled.");
        }

        /// <summary>
        /// Admin tu choi (C15): du an ve Nhap, ky quy da hoan. Tieu de dung ly do admin ghi de nguoi thue biet can sua gi.
        /// </summary>
        public static NoiDung DuAnBiTuChoi(Guid projectId, string? lyDo)
        {
            bool coLyDo = !string.IsNullOrWhiteSpace(lyDo);
            string ly = coLyDo ? lyDo!.Trim().TrimEnd('.') : "admin không nêu lý do";
            return new NoiDung("Dự án bị từ chối",
                "Dự án bị từ chối: " + ly + " — đã về Nháp, tiền ký quỹ đã hoàn. Sửa dự án rồi gửi duyệt lại.",
                "/projects/" + projectId)
                .En("Project rejected",
                    "Project rejected: " + (coLyDo ? ly : "no reason given") + " — it is back in Draft and the escrow has been refunded. Edit it and submit again.");
        }

        /// <summary>Qua han cho duyet (worker tu dua ve Nhap): ky quy da hoan, nguoi thue gui lai duoc.</summary>
        public static NoiDung DuAnChoDuyetQuaHan(Guid projectId)
        {
            return new NoiDung("Dự án chờ duyệt quá hạn",
                "Dự án chờ duyệt quá hạn — đã về Nháp, tiền ký quỹ đã hoàn. Bạn có thể gửi duyệt lại bất cứ lúc nào.",
                "/projects/" + projectId)
                .En("Project approval timed out",
                    "The project waited too long for approval — it is back in Draft and the escrow has been refunded. You can submit it again any time.");
        }

        public static NoiDung HoanKyQuy(Guid projectId, long vnd)
        {
            return new NoiDung("Hoàn ký quỹ", "Đã hoàn " + Tien(vnd) + " ký quỹ chưa dùng về ví người thuê.", "/projects/" + projectId)
                .En("Escrow refunded", TienEn(vnd) + " of unused escrow has been returned to your business wallet.");
        }

        // ---- ket qua cham ca du an (docs 3.18) ----

        /// <param name="duocThuong">Trong n suat thuong (n bai dat giong da so nhat — 3.38). false = dat nhung ngoai suat.</param>
        public static NoiDung BaiDat(Guid attemptId, int phanTram, int nguong, bool dungDaSo, bool duocThuong)
        {
            string ly = dungDaSo
                ? "Bạn giống đa số " + phanTram + "% (ngưỡng " + nguong + "%) và đúng hết câu kiểm tra."
                : "Bạn đúng hết câu kiểm tra (dự án có quá ít bài nộp để so đa số).";
            string lyEn = dungDaSo
                ? "You matched the majority on " + phanTram + "% (threshold " + nguong + "%) and answered every check question correctly."
                : "You answered every check question correctly (too few submissions to compare with the majority).";
            if (!duocThuong)
            {
                return new NoiDung(
                        "Bài làm đạt nhưng chưa lọt vào suất thưởng",
                        ly + " Dự án chỉ thưởng cho số bài đạt giống đa số nhất bằng số suất — các suất đã được trao cho bài giống đa số hơn bạn. Kết quả của bạn vẫn được tính vào uy tín.",
                        "/attempts/" + attemptId)
                    .En("Passed, but not within the reward slots",
                        lyEn + " The project rewards only the passing submissions that best match the majority, one per slot — all slots went to closer matches. Your result still counts toward your reputation.");
            }

            return new NoiDung("Bài làm đã đạt", ly + " Tiền thưởng của dự án đã được trả vào ví.", "/attempts/" + attemptId)
                .En("Attempt passed", lyEn + " The project reward has been paid to your wallet.");
        }

        /// <summary>Bai chua dat nguong nhung duoc thuong vi du an lap suat con trong (giong da so nhieu nhat).</summary>
        public static NoiDung BaiLapSuat(Guid attemptId, int phanTram, int nguong)
        {
            return new NoiDung(
                    "Bài làm được thưởng (lấp suất còn trống)",
                    "Bạn giống đa số " + phanTram + "%, chưa tới ngưỡng " + nguong + "%, nhưng dự án còn suất trống và bạn nằm trong nhóm giống đa số nhất (đúng hết câu kiểm tra). Tiền thưởng của dự án đã được trả vào ví.",
                    "/attempts/" + attemptId)
                .En("Rewarded (unfilled slot)",
                    "You matched the majority on " + phanTram + "%, below the " + nguong + "% threshold, but the project had unfilled slots and you were among the closest to the majority (all check questions correct). The project reward has been paid to your wallet.");
        }

        public static NoiDung BaiTruot(Guid attemptId, int phanTram, int nguong, int vangDung, int vangTong, bool dungDaSo)
        {
            List<string> ly = new List<string>();
            List<string> lyEn = new List<string>();
            if (dungDaSo && phanTram < nguong)
            {
                ly.Add("giống đa số " + phanTram + "% (cần từ " + nguong + "%)");
                lyEn.Add("matched the majority on " + phanTram + "% (needs " + nguong + "%)");
            }

            if (vangDung < vangTong)
            {
                ly.Add("đúng " + vangDung + "/" + vangTong + " câu kiểm tra");
                lyEn.Add(vangDung + "/" + vangTong + " check questions correct");
            }

            return new NoiDung("Bài làm chưa đạt",
                "Bài của bạn " + string.Join(", ", ly) + ". Kết quả chấm là kết quả cuối cùng.", "/attempts/" + attemptId)
                .En("Attempt not passed", "Your attempt " + string.Join(", ", lyEn) + ". The grading result is final.");
        }

        public static NoiDung DuAnDaCham(Guid projectId, int soDat, int soThuong, int soBai)
        {
            return new NoiDung("Dự án đã chấm xong",
                soDat + "/" + soBai + " bài đạt, " + soThuong + " bài giống đa số nhất được trả thưởng. Kết quả gán nhãn đã sẵn sàng; phần ký quỹ còn dư được hoàn về ví ngay.",
                "/projects/" + projectId)
                .En("Project graded",
                    soDat + "/" + soBai + " attempts passed; the " + soThuong + " closest to the majority were paid. Results are ready; unused escrow is returned to your wallet right away.");
        }

        /// <summary>soKhoan &gt; 1: da gop nhieu khoan thu (vnd la tong).</summary>
        public static NoiDung TienKhaDung(long vnd, int soKhoan)
        {
            string sau = soKhoan > 1 ? " (" + soKhoan + " khoản)" : string.Empty;
            string sauEn = soKhoan > 1 ? " (" + soKhoan + " items)" : string.Empty;
            return new NoiDung("Bạn vừa nhận tiền", Tien(vnd) + sau + " đã vào số dư khả dụng — có thể rút ngay.", "/ledger/me")
                .En("Funds received", TienEn(vnd) + sauEn + " added to your available balance — ready to withdraw.");
        }

        public static NoiDung RutThanhCong(long vnd)
        {
            return new NoiDung("Rút tiền thành công", "Đã chuyển " + Tien(vnd) + " về tài khoản ngân hàng của bạn.", "/ledger/withdrawals")
                .En("Withdrawal completed", TienEn(vnd) + " has been transferred to your bank account.");
        }

        public static NoiDung RutThatBai(string lyDo)
        {
            return new NoiDung("Rút tiền thất bại", "Lý do: " + lyDo + ". Tiền đã được trả lại ví khả dụng.", "/ledger/withdrawals")
                .En("Withdrawal failed", "Reason: " + lyDo + ". The money has been returned to your available balance.");
        }

        public static NoiDung RutBiTuChoi(long vnd, string lyDo)
        {
            return new NoiDung("Lệnh rút bị từ chối",
                "Lệnh rút " + Tien(vnd) + " bị quản trị viên từ chối. Lý do: " + lyDo + ". Tiền đã về lại ví.", "/ledger/withdrawals")
                .En("Withdrawal rejected", "Your withdrawal of " + TienEn(vnd) + " was rejected by an administrator. Reason: " + lyDo + ". The money is back in your wallet.");
        }

        // ---- viec cho admin (C17): lenh rut da duyet qua lau chua chuyen ----

        /// <summary>Duong dan man "Chi tien rut" loc dung mot lenh (frontend admin).</summary>
        public static string LinkChiTienRut(Guid withdrawalId)
        {
            return "/admin/chi-tien?id=" + withdrawalId.ToString("D");
        }

        /// <summary>
        /// Thong bao cho CA NHOM ADMIN (mot dong, moi admin doc chung): lenh rut da duyet qua han chua chuyen. Loi le doi thuong
        /// cua nguoi van hanh — khong ten dich vu / khoa tho.
        /// </summary>
        public static NoiDung LenhRutQuaHanChuaChuyen(Guid withdrawalId, long vnd, DateTimeOffset duyetLuc)
        {
            string gio = GioNgayVietNam(duyetLuc);
            string gioEn = GioNgayVietNam(duyetLuc) + " (UTC+7)";
            return new NoiDung("Lệnh rút tiền chưa được chuyển",
                "Lệnh rút " + Tien(vnd) + " duyệt lúc " + gio + " chưa được chuyển — vào Chi tiền rút.",
                LinkChiTienRut(withdrawalId))
                .En("Withdrawal not transferred yet",
                    "The withdrawal of " + TienEn(vnd) + " approved at " + gioEn + " has not been transferred — open Payouts.");
        }

        // ---- cap do, huy hieu (FL-12) ----

        /// <summary>Admin xac nhan gian lan va tru uy tin (3.44). sau co the tru it hon diem vi thap nhat la 0.</summary>
        public static NoiDung TruUyTin(int diem, int truoc, int sau, string lyDo)
        {
            return new NoiDung("Uy tín bị trừ do vi phạm",
                "Quản trị viên xác nhận vi phạm quy định làm bài và trừ " + diem + " điểm uy tín (" + truoc + " → " + sau + "). Lý do: "
                + lyDo + ". Uy tín sẽ tăng dần trở lại khi bạn làm tốt các bài tiếp theo.",
                "/me/level")
                .En("Reputation reduced for a violation",
                    "An administrator confirmed a violation of the task rules and deducted " + diem + " reputation points (" + truoc + " → " + sau
                    + "). Reason: " + lyDo + ". Your reputation will recover as you complete further tasks well.");
        }

        public static NoiDung CapDoMoi(int cap)
        {
            return new NoiDung("Cấp độ mới: " + cap, "Cấp độ của bạn giờ là " + cap + ". Một số dự án yêu cầu cấp độ tối thiểu để nhận việc.", "/me/level")
                .En("New level: " + cap, "You are now level " + cap + ". Some projects require a minimum level to take tasks.");
        }

        public static NoiDung HuyHieuMoi(string ten)
        {
            return new NoiDung("Huy hiệu mới", "Bạn vừa đạt huy hiệu “" + ten + "”.", "/me/level")
                .En("New badge", "You just earned the “" + ten + "” badge.");
        }

        // ---- thanh vien du an: moi, don xin tham gia ----

        public static NoiDung DuocThemVaoDuAn(Guid projectId, string? tenDuAn)
        {
            return new NoiDung("Bạn được mời vào dự án",
                "Chủ dự án đã thêm bạn vào " + TenDuAn(tenDuAn) + ". Bạn có thể bắt đầu nhận task.", "/projects/" + projectId)
                .En("You were added to a project", "The project owner added you to " + TenDuAnEn(tenDuAn) + ". You can start taking tasks.");
        }

        public static NoiDung DonThamGiaMoi(Guid projectId, string tenDuAn, int? diem)
        {
            return new NoiDung("Đơn xin tham gia mới",
                "Có labeler xin tham gia " + TenDuAn(tenDuAn) + (diem.HasValue ? " (bài test đầu vào đạt " + diem.Value + "%)" : string.Empty) + ".",
                "/projects/" + projectId + "/join-requests")
                .En("New join request",
                    "A labeler asked to join " + TenDuAnEn(tenDuAn) + (diem.HasValue ? " (entrance test score " + diem.Value + "%)" : string.Empty) + ".");
        }

        /// <summary>Ly do he thong tu tu choi don qua han (project-svc, join_request_ttl).</summary>
        public const string LyDoHetHan = "het_han";

        public static NoiDung KetQuaDonThamGia(Guid projectId, string tenDuAn, bool duyet, string? lyDo)
        {
            if (duyet)
            {
                return new NoiDung("Đơn xin tham gia được duyệt",
                    "Bạn đã là thành viên " + TenDuAn(tenDuAn) + ". Bạn có thể bắt đầu nhận task.", "/projects/" + projectId)
                    .En("Join request approved", "You are now a member of " + TenDuAnEn(tenDuAn) + ". You can start taking tasks.");
            }

            if (string.Equals(lyDo, LyDoHetHan, StringComparison.Ordinal))
            {
                return new NoiDung("Đơn xin tham gia đã hết hạn",
                    "Chủ " + TenDuAn(tenDuAn) + " chưa xử lý đơn của bạn trong thời hạn nên đơn đã tự đóng. Bạn có thể xin lại.",
                    "/projects/join-requests/mine")
                    .En("Join request expired",
                        "The owner of " + TenDuAnEn(tenDuAn) + " did not review your request in time, so it was closed. You may apply again.");
            }

            bool coLyDo = !string.IsNullOrWhiteSpace(lyDo);
            return new NoiDung("Đơn xin tham gia bị từ chối",
                "Đơn xin tham gia " + TenDuAn(tenDuAn) + " bị từ chối" + (coLyDo ? ". Lý do: " + lyDo + "." : "."),
                "/projects/join-requests/mine")
                .En("Join request rejected", "Your request to join " + TenDuAnEn(tenDuAn) + " was rejected" + (coLyDo ? ". Reason: " + lyDo + "." : "."));
        }

        /// <summary>
        /// Chu du an chan labeler khoi mot du an (member.blocked, via = project). Bai da nop bi huy (voidedSubmittedCount > 0)
        /// thi noi ro la khong duoc tinh. Link ve "Bai lam cua toi" — mo du an se 404 vi da bi chan.
        /// </summary>
        public static NoiDung BiChanKhoiDuAn(string? tenDuAn, int? soBaiDaNopBiHuy)
        {
            bool coBaiHuy = soBaiDaNopBiHuy.HasValue && soBaiDaNopBiHuy.Value > 0;
            return new NoiDung("Bạn đã bị chặn khỏi dự án",
                "Bạn đã bị chủ dự án chặn khỏi " + TenDuAn(tenDuAn) + (coBaiHuy ? "; bài đã nộp không được tính." : "."),
                "/viec-cua-toi")
                .En("You were blocked from a project",
                    "The project owner blocked you from " + TenDuAnEn(tenDuAn) + (coBaiHuy ? "; your submitted answers will not be counted." : "."));
        }

        /// <summary>
        /// Nguoi thue dua labeler vao DANH SACH CHAN (owner_blocklist.changed, kien truc 3.74): MOT thong bao gop cho moi lan chan,
        /// khong phai mot thong bao moi du an. soDuAn = so du an cua nguoi thue vua chan labeler; soBaiHuy &gt; 0 thi noi ro bai da
        /// nop o cac du an chua ket thuc khong duoc tinh. Link ve "Bai lam cua toi" — mo du an se 404 vi da bi chan.
        /// </summary>
        public static NoiDung BiNguoiThueChan(int soDuAn, int? soBaiHuy)
        {
            bool coBaiHuy = soBaiHuy.HasValue && soBaiHuy.Value > 0;
            string vn = soDuAn == 1 ? "1 dự án" : soDuAn + " dự án";
            string en = soDuAn == 1 ? "1 project" : soDuAn + " projects";
            return new NoiDung("Bạn đã bị người thuê chặn",
                "Một người thuê đã chặn bạn: bạn không còn vào được " + vn + " của họ" + (coBaiHuy ? "; bài đã nộp ở các dự án chưa kết thúc không được tính." : "."),
                "/viec-cua-toi")
                .En("You were blocked by a requester",
                    "A requester blocked you: you can no longer access " + en + " of theirs" + (coBaiHuy ? "; your submitted answers in unfinished projects will not be counted." : "."));
        }

        /// <summary>Loi moi vao du an cho NGUOI DA CO tai khoan (thong bao trong ung dung + email theo tuy chon).</summary>
        public static NoiDung LoiMoiDuAn(Guid projectId, string tenDuAn, bool canDongY, DateTimeOffset hetHan)
        {
            string dongY = canDongY ? " Dự án có nội dung cần bạn đọc và đồng ý điều khoản trước khi nhận." : string.Empty;
            string dongYEn = canDongY ? " The project requires you to read and accept its terms before accepting." : string.Empty;
            return new NoiDung("Lời mời tham gia dự án",
                "Bạn được mời tham gia " + TenDuAn(tenDuAn) + ". Lời mời hết hạn lúc " + GioVietNam(hetHan) + "." + dongY,
                "/projects/invitations")
                .En("Project invitation",
                    "You are invited to join " + TenDuAnEn(tenDuAn) + ". The invitation expires at " + GioUtc(hetHan) + "." + dongYEn);
        }

        /// <summary>Du an labeler da thich sap het han chot ma chua nop bai (reco-svc, kien truc 3.40).</summary>
        public static NoiDung DuAnDaThichSapHetHan(Guid projectId, string tenDuAn, DateTimeOffset hanChot)
        {
            return new NoiDung("Dự án bạn đã thích sắp hết hạn",
                TenDuAn(tenDuAn) + " nhận bài tới " + GioVietNam(hanChot) + ". Làm ngay để kịp nhận thưởng.",
                "/cho/" + projectId)
                .En("A project you liked closes soon",
                    TenDuAnEn(tenDuAn) + " accepts submissions until " + GioUtc(hanChot) + ". Start now to be in time for the reward.");
        }

        /// <summary>Email moi NGUOI CHUA CO tai khoan: dang ky bang dung email nay thi loi moi tu gan vao tai khoan.</summary>
        public static NoiDung EmailLoiMoiNguoiMoi(string tenDuAn, string linkDangKy, DateTimeOffset hetHan)
        {
            return new NoiDung("Lời mời tham gia dự án “" + tenDuAn + "” trên Crowd Label",
                "Xin chào,\n\nBạn được mời tham gia dự án gán nhãn “" + tenDuAn + "” trên Crowd Label.\n"
                + "Đăng ký tài khoản bằng chính địa chỉ email này để nhận lời mời:\n" + linkDangKy + "\n\n"
                + "Lời mời hết hạn lúc " + GioVietNam(hetHan) + ". Nếu bạn không quen dự án này, hãy bỏ qua email.\n\n— Crowd Label",
                null)
                .En("Invitation to join “" + tenDuAn + "” on Crowd Label",
                    "Hello,\n\nYou are invited to join the labeling project “" + tenDuAn + "” on Crowd Label.\n"
                    + "Sign up with this exact email address to receive the invitation:\n" + linkDangKy + "\n\n"
                    + "The invitation expires at " + GioUtc(hetHan) + ". If you don't recognise this project, ignore this email.\n\n— Crowd Label");
        }

        private static string TenDuAn(string? ten)
        {
            return string.IsNullOrWhiteSpace(ten) ? "dự án" : "dự án “" + ten + "”";
        }

        private static string TenDuAnEn(string? ten)
        {
            return string.IsNullOrWhiteSpace(ten) ? "the project" : "the project “" + ten + "”";
        }

        // ---- bao mat tai khoan: 2FA, xac minh danh tinh (FC-04, FP-05) ----

        /// <summary>Bat / tat 2FA — BAT BUOC email: ke chiem tai khoan tat 2FA thi chu that biet ngay.</summary>
        public static NoiDung HaiLopThayDoi(bool bat, string lyDo)
        {
            string ai = string.Equals(lyDo, "admin_reset", StringComparison.Ordinal)
                ? "Quản trị viên đã đặt lại xác thực hai lớp cho tài khoản của bạn."
                : (bat ? "Xác thực hai lớp vừa được BẬT cho tài khoản của bạn." : "Xác thực hai lớp vừa bị TẮT trên tài khoản của bạn.");
            string aiEn = string.Equals(lyDo, "admin_reset", StringComparison.Ordinal)
                ? "An administrator has reset two-factor authentication on your account."
                : (bat ? "Two-factor authentication was just ENABLED on your account." : "Two-factor authentication was just DISABLED on your account.");
            return new NoiDung(bat ? "Đã bật xác thực hai lớp" : "Xác thực hai lớp đã tắt",
                ai + " Nếu không phải bạn, hãy đổi mật khẩu ngay và liên hệ quản trị viên.", "/me/security")
                .En(bat ? "Two-factor authentication enabled" : "Two-factor authentication disabled",
                    aiEn + " If this wasn't you, change your password immediately and contact an administrator.");
        }

        public static NoiDung XacMinhDanhTinhDaNop()
        {
            return new NoiDung("Đã nhận hồ sơ xác minh danh tính",
                "Hồ sơ của bạn đang chờ quản trị viên xem xét. Bạn sẽ nhận thông báo khi có kết quả.", "/me/identity-verification")
                .En("Identity verification received", "Your documents are waiting for review. You will be notified of the result.");
        }

        public static NoiDung XacMinhDanhTinhDuyet()
        {
            return new NoiDung("Danh tính đã được xác minh",
                "Hồ sơ xác minh danh tính của bạn đã được duyệt. Bạn có thể publish dự án và tham gia dự án yêu cầu xác minh.", "/me/identity-verification")
                .En("Identity verified", "Your identity has been verified. You can now publish projects and join projects that require verification.");
        }

        public static NoiDung XacMinhDanhTinhTuChoi(string lyDo)
        {
            return new NoiDung("Hồ sơ xác minh danh tính bị từ chối",
                "Lý do: " + lyDo + ". Bạn có thể nộp lại hồ sơ.", "/me/identity-verification")
                .En("Identity verification rejected", "Reason: " + lyDo + ". You may resubmit your documents.");
        }

        // ---- thong bao toan he thong (FM-09) ----

        public static NoiDung ThongBaoHeThong(string tieuDe, string noiDung)
        {
            return new NoiDung(tieuDe, noiDung, null);
        }

        // ---- loi he thong cho doi ky thuat (kien truc 3.29, loai 3) ----

        public static NoiDung EmailCanhBaoDlq(string hangDoi, long soMessage, int nguong)
        {
            return new NoiDung("[Crowd Label] Lỗi hệ thống: DLQ " + hangDoi + " có " + soMessage + " message",
                "Hàng lỗi " + hangDoi + " đang có " + soMessage + " message (ngưỡng " + nguong + ").\n"
                + "Đây là event lỗi KỸ THUẬT đã thử lại nhiều lần không được. Xem số message ở RabbitMQ management (hàng đợi .dlq).\n"
                + "Tra log Error của service tương ứng trên Kibana (app.LogLevel : Error and app.Message : DLQ), sửa nguyên nhân rồi đưa message lại hàng đợi chính.\n\n— admin-svc",
                null);
        }

        public static NoiDung EmailCanhBaoDoiSoat(string khuVuc, string ngay, string loai, int soLuong, string tomTat)
        {
            string ten = khuVuc == "cong_thanh_toan" ? "đối soát với cổng thanh toán" : "đối soát sổ cái";
            return new NoiDung("[Crowd Label] Lỗi " + ten + " ngày " + ngay + ": " + loai + " (" + soLuong + ")",
                "Job " + ten + " ngày " + ngay + " phát hiện " + soLuong + " trường hợp loại " + loai + ".\n\n"
                + tomTat + "\n\n"
                + "Chi tiết từng tài khoản / giao dịch xem qua API đối soát (" + (khuVuc == "cong_thanh_toan" ? "GET /payments/admin/reconciliation" : "GET /ledger/admin/reconciliation")
                + ", cần token admin) và log Error của service trên Kibana (app.Message : doi soat).\n"
                + "Nếu lỗi còn đó, hệ thống nhắc lại tối đa mỗi ngày một lần cho cùng một ngày lệch; hết lỗi thì tự ngừng nhắc.\n\n— " + (khuVuc == "cong_thanh_toan" ? "payment-svc" : "ledger-svc"),
                null);
        }

        /// <summary>
        /// ops.technical_alert (kien truc 3.74): mot ca du lieu hong / code loi do kiem tra chay nen phat hien — email doi ky thuat,
        /// MOT lan cho moi ca. Cat cho vua cot (tieu de 200, noi dung 4000).
        /// </summary>
        public static NoiDung EmailCanhBaoKyThuat(string nguon, string loai, string tieuDe, string moTa, string maCa, Guid? projectId, Guid? userId, long? soTien)
        {
            string tieu = "[Crowd Label] Ca kỹ thuật: " + tieuDe;
            if (tieu.Length > 200)
            {
                tieu = tieu.Substring(0, 200);
            }

            string noiDung = moTa + "\n\n"
                + "Nguồn: " + nguon + " | loại: " + loai + "\n"
                + (projectId.HasValue ? "Dự án: " + projectId.Value.ToString("D") + "\n" : string.Empty)
                + (userId.HasValue ? "Người liên quan: " + userId.Value.ToString("D") + "\n" : string.Empty)
                + (soTien.HasValue ? "Số tiền: " + soTien.Value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " đ\n" : string.Empty)
                + "Mã ca: " + maCa + "\n\n"
                + "Ca này chỉ xảy ra khi code lỗi hoặc dữ liệu hỏng — không phải việc nghiệp vụ hằng ngày, admin không có màn xử lý. "
                + "Tra log Error của service nguồn trên Kibana (app.LogLevel : Error), sửa nguyên nhân / dữ liệu rồi báo lại. "
                + "Mỗi ca chỉ gửi MỘT email (theo mã ca), kể cả khi kiểm tra chạy lại.\n\n— " + nguon;
            if (noiDung.Length > 4000)
            {
                noiDung = noiDung.Substring(0, 4000);
            }

            return new NoiDung(tieu, noiDung, null);
        }

        // ---- email giao dich (FC-01, FC-03) ----

        public static string EmailXacThuc(string ten, string link, DateTimeOffset hetHan)
        {
            return ThuXacThuc(ten, link, hetHan).NoiDungChinh;
        }

        public static string EmailDatLaiMatKhau(string ten, string link, DateTimeOffset hetHan)
        {
            return ThuDatLaiMatKhau(ten, link, hetHan).NoiDungChinh;
        }

        public static NoiDung ThuXacThuc(string ten, string link, DateTimeOffset hetHan)
        {
            return new NoiDung("Xác thực email Crowd Label",
                "Xin chào " + ten + ",\n\n"
                + "Bấm vào link dưới đây để xác thực email tài khoản Crowd Label:\n" + link + "\n\n"
                + "Link hết hạn lúc " + GioVietNam(hetHan) + ". Nếu bạn không đăng ký, hãy bỏ qua email này.\n\n"
                + "— Crowd Label",
                null)
                .En("Verify your Crowd Label email",
                    "Hello " + ten + ",\n\n"
                    + "Click the link below to verify the email of your Crowd Label account:\n" + link + "\n\n"
                    + "The link expires at " + GioUtc(hetHan) + ". If you didn't sign up, ignore this email.\n\n"
                    + "— Crowd Label");
        }

        public static NoiDung ThuDatLaiMatKhau(string ten, string link, DateTimeOffset hetHan)
        {
            return new NoiDung("Đặt lại mật khẩu Crowd Label",
                "Xin chào " + ten + ",\n\n"
                + "Bấm vào link dưới đây để đặt mật khẩu mới:\n" + link + "\n\n"
                + "Link dùng một lần, hết hạn lúc " + GioVietNam(hetHan) + ". Đặt lại mật khẩu sẽ đăng xuất mọi thiết bị.\n"
                + "Nếu bạn không yêu cầu, hãy bỏ qua email này — mật khẩu hiện tại vẫn giữ nguyên.\n\n"
                + "— Crowd Label",
                null)
                .En("Reset your Crowd Label password",
                    "Hello " + ten + ",\n\n"
                    + "Click the link below to set a new password:\n" + link + "\n\n"
                    + "The link can be used once and expires at " + GioUtc(hetHan) + ". Resetting your password signs out all devices.\n"
                    + "If you didn't request this, ignore this email — your current password stays the same.\n\n"
                    + "— Crowd Label");
        }

        /// <summary>Gio Viet Nam dang ngan "09:00 10/12" (khong nam, khong ghi chu mui gio).</summary>
        public static string GioNgayVietNam(DateTimeOffset luc)
        {
            return luc.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM", CultureInfo.InvariantCulture);
        }

        public static string GioVietNam(DateTimeOffset luc)
        {
            return luc.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture) + " (giờ Việt Nam)";
        }

        public static string GioUtc(DateTimeOffset luc)
        {
            return luc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
        }
    }
}
