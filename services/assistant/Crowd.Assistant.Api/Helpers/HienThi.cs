using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>
    /// Dinh dang so lieu truoc khi dua cho model: tien, ngay gio, thoi gian cho, ten trang thai tieng Viet. Model chi viec CHEP,
    /// khong phai tu quy doi (luat "chi dung so lieu lay tu cong cu"). Khong dung CultureInfo de ket qua giong nhau moi may chu.
    /// </summary>
    public static class HienThi
    {
        public static readonly TimeSpan LechVietNam = TimeSpan.FromHours(7);

        private static readonly string[] ThuTrongTuan = new string[] { "Chủ nhật", "Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy" };

        private static readonly Dictionary<string, string> TrangThaiDuAn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["draft"] = "Nháp",
            ["pendingEscrow"] = "Đang ký quỹ",
            ["pendingApproval"] = "Chờ admin duyệt",
            ["running"] = "Đang chạy",
            ["paused"] = "Tạm dừng",
            ["grading"] = "Đang chấm",
            ["completed"] = "Hoàn thành",
            ["cancelled"] = "Đã huỷ",
        };

        private static readonly Dictionary<string, string> TrangThaiBaiLam = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["inProgress"] = "Đang làm",
            ["submitted"] = "Đã nộp",
            ["expired"] = "Hết giờ",
            ["cancelled"] = "Đã huỷ",
            ["voidedByOwner"] = "Bị huỷ do chủ dự án chặn",
        };

        private static readonly Dictionary<string, string> TrangThaiDonThamGia = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["pending"] = "Đang chờ chủ dự án duyệt",
            ["approved"] = "Đã được duyệt",
            ["rejected"] = "Bị từ chối",
            ["cancelled"] = "Đã rút đơn",
        };

        private static readonly Dictionary<string, string> TrangThaiLenhRut = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["pendingApproval"] = "Chờ admin duyệt",
            ["requested"] = "Đã duyệt, chờ chuyển khoản",
            ["completed"] = "Đã chuyển tiền",
            ["failed"] = "Chuyển không được, tiền đã hoàn về ví",
            ["rejected"] = "Bị từ chối, tiền đã hoàn về ví",
        };

        private static readonly Dictionary<string, string> GiaiDoan = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["open"] = "Đang nhận bài",
            ["finished"] = "Đã đóng thu bài, đang chấm",
            ["settled"] = "Đã chốt kết quả",
        };

        private static readonly Dictionary<string, string> LoaiDuLieu = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image"] = "ảnh",
            ["text"] = "văn bản",
            ["audio"] = "âm thanh",
            ["video"] = "video",
            ["pointcloud"] = "đám mây điểm",
        };

        /// <summary>50000 → "50.000 đồng" (dau cham ngan cach hang nghin).</summary>
        public static string Tien(long vnd)
        {
            bool am = vnd < 0;
            decimal tuyetDoi = Math.Abs((decimal)vnd);
            string so = tuyetDoi.ToString("0", CultureInfo.InvariantCulture);
            StringBuilder sb = new StringBuilder();
            int dem = 0;
            for (int i = so.Length - 1; i >= 0; i--)
            {
                sb.Insert(0, so[i]);
                dem++;
                if (dem % 3 == 0 && i > 0)
                {
                    sb.Insert(0, '.');
                }
            }

            return (am ? "-" : string.Empty) + sb + " đồng";
        }

        /// <summary>Gio Viet Nam, dang "15/12/2026 14:30".</summary>
        public static string NgayGio(DateTimeOffset t)
        {
            DateTimeOffset vn = t.ToOffset(LechVietNam);
            return vn.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Ngay(DateTimeOffset t)
        {
            return t.ToOffset(LechVietNam).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>"Thứ ba, 15/12/2026" theo gio Viet Nam.</summary>
        public static string HomNay(DateTimeOffset bayGio)
        {
            DateTimeOffset vn = bayGio.ToOffset(LechVietNam);
            return ThuTrongTuan[(int)vn.DayOfWeek] + ", " + vn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>"2 ngày 3 giờ" / "5 giờ 10 phút" / "dưới 1 phút" — khoang tu <paramref name="tu"/> toi <paramref name="den"/>.</summary>
        public static string KhoangCho(DateTimeOffset tu, DateTimeOffset den)
        {
            TimeSpan k = den - tu;
            if (k < TimeSpan.Zero)
            {
                k = TimeSpan.Zero;
            }

            if (k.TotalMinutes < 1)
            {
                return "dưới 1 phút";
            }

            if (k.TotalHours < 1)
            {
                return (int)k.TotalMinutes + " phút";
            }

            if (k.TotalDays < 1)
            {
                return (int)k.TotalHours + " giờ " + k.Minutes + " phút";
            }

            return (int)k.TotalDays + " ngày " + k.Hours + " giờ";
        }

        /// <summary>"2 ngày 3 giờ (từ 13/12/2026 08:00)".</summary>
        public static string ChoTu(DateTimeOffset tu, DateTimeOffset bayGio)
        {
            return KhoangCho(tu, bayGio) + " (từ " + NgayGio(tu) + ")";
        }

        public static string TrangThaiDuAnVn(string? ma)
        {
            return Tra(TrangThaiDuAn, ma);
        }

        public static string TrangThaiBaiLamVn(string? ma)
        {
            return Tra(TrangThaiBaiLam, ma);
        }

        public static string TrangThaiDonThamGiaVn(string? ma)
        {
            return Tra(TrangThaiDonThamGia, ma);
        }

        public static string TrangThaiLenhRutVn(string? ma)
        {
            return Tra(TrangThaiLenhRut, ma);
        }

        public static string GiaiDoanVn(string? ma)
        {
            return Tra(GiaiDoan, ma);
        }

        public static string LoaiDuLieuVn(string? ma)
        {
            return Tra(LoaiDuLieu, ma);
        }

        /// <summary>Gia tri gui API (camelCase) cua trang thai du an, tu ma than thien model dung (nhap, dang_chay...). null = khong hop le.</summary>
        public static string? MaTrangThaiDuAn(string? thanThien)
        {
            switch (thanThien)
            {
                case "nhap": return "draft";
                case "cho_duyet": return "pendingApproval";
                case "dang_chay": return "running";
                case "tam_dung": return "paused";
                case "dang_cham": return "grading";
                case "hoan_thanh": return "completed";
                case "da_huy": return "cancelled";
                default: return null;
            }
        }

        public static string CatChu(string? s, int toiDa)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }

            string gon = s.Trim();
            if (gon.Length <= toiDa)
            {
                return gon;
            }

            int cat = toiDa;
            if (char.IsHighSurrogate(gon[cat - 1]))
            {
                cat--;
            }

            return string.Concat(gon.AsSpan(0, cat), "…");
        }

        /// <summary>Bo dau tieng Viet + ha chu thuong ("Phân loại ẢNH" → "phan loai anh"): so khop ten du an khong phan biet dau.</summary>
        public static string BoDau(string? s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }

            string d = s.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                UnicodeCategory loai = CharUnicodeInfo.GetUnicodeCategory(c);
                if (loai == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (c == 'đ' || c == 'Đ')
                {
                    sb.Append('d');
                }
                else
                {
                    sb.Append(char.ToLowerInvariant(c));
                }
            }

            return string.Join(" ", sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        private static string Tra(Dictionary<string, string> bang, string? ma)
        {
            if (string.IsNullOrEmpty(ma))
            {
                return string.Empty;
            }

            string? vn;
            return bang.TryGetValue(ma, out vn) ? vn : ma;
        }
    }
}
