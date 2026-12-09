using System;

namespace Crowd.Admin.Api.Entities
{
    /// <summary>
    /// Mot VIEC CAN XU LY TAY (kien truc 3.29, loai 2; bang rieng tu 3.33): he thong khong tu xu ly duoc (vd thuong
    /// khong chi duoc vi du an khong co ky quy), admin lam ngoai he thong roi danh dau xong. Du lieu RIENG cua admin-svc
    /// — dung tu manual_action.required, khong phai ban sao cua service nao. Tao / dong tu event o ViecTayProcessors (kien truc 3.56).
    /// </summary>
    public sealed class ViecTay
    {
        private ViecTay()
        {
            Kind = string.Empty;
            Title = string.Empty;
            Detail = string.Empty;
            Status = string.Empty;
        }

        /// <summary>actionId cua manual_action.required (khoa chinh — giao lai khong tao trung).</summary>
        public Guid ActionId { get; private set; }

        /// <summary>Ma loai viec on dinh (vd thuong_khong_chi_duoc) — de loc.</summary>
        public string Kind { get; private set; }

        public string Title { get; private set; }

        /// <summary>Mo ta viec can lam, loi thuong cho admin.</summary>
        public string Detail { get; private set; }

        public Guid? ProjectId { get; private set; }

        /// <summary>Nguoi lien quan (nguoi lam, nguoi thue...).</summary>
        public Guid? UserId { get; private set; }

        public long? AmountVnd { get; private set; }

        /// <summary>pending | resolved</summary>
        public string Status { get; private set; }

        /// <summary>Admin ghi da xu ly the nao.</summary>
        public string? Note { get; private set; }

        public DateTimeOffset OpenedAt { get; private set; }

        public DateTimeOffset? ResolvedAt { get; private set; }

        public Guid? ResolvedBy { get; private set; }

        public const int TieuDeToiDa = 300;
        public const int ChiTietToiDa = 1000;
        public const int LoaiToiDa = 60;

        /// <summary>Mo viec moi tu manual_action.required. Chuoi qua dai bi cat cho vua cot.</summary>
        public static ViecTay Mo(Guid actionId, string kind, string title, string detail, Guid? projectId, Guid? userId, long? amountVnd, DateTimeOffset luc)
        {
            ViecTay v = new ViecTay();
            v.ActionId = actionId;
            v.Kind = Cat(string.IsNullOrWhiteSpace(kind) ? "khac" : kind, LoaiToiDa);
            v.Title = Cat(title ?? string.Empty, TieuDeToiDa);
            v.Detail = Cat(detail ?? string.Empty, ChiTietToiDa);
            v.ProjectId = projectId;
            v.UserId = userId;
            v.AmountVnd = amountVnd;
            v.Status = "pending";
            v.OpenedAt = luc;
            return v;
        }

        private static string Cat(string s, int toiDa)
        {
            return s.Length > toiDa ? s.Substring(0, toiDa) : s;
        }
    }
}
