using System;

namespace Crowd.Assistant.Api.Entities
{
    /// <summary>
    /// Mot tin trong cuoc tro chuyen (bang messages). Bang CHIA PHAN VUNG theo created_at (moi ngay UTC mot phan vung,
    /// messages_pYYYYMMDD): khoa chinh (id, created_at), khong co khoa ngoai, xoa cu bang cach bo ca phan vung.
    /// </summary>
    public sealed class TinNhan
    {
        public const string NguoiDung = "user";
        public const string TroLy = "assistant";

        public Guid Id { get; set; }

        public Guid ConversationId { get; set; }

        /// <summary>Duy nhat trong mot cuoc nho giu luot (khong co UNIQUE xuyen phan vung).</summary>
        public int Seq { get; set; }

        public string Sender { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;

        /// <summary>Trang nguoi dung dang dung luc hoi (chi cau hoi).</summary>
        public string? Page { get; set; }

        /// <summary>JSON mang [{label, href}] — the hanh dong kem cau tra loi; null = khong co.</summary>
        public string? ActionsJson { get; set; }

        /// <summary>Ten cac cong cu da goi (chi cau tra loi).</summary>
        public string[]? ToolsUsed { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
