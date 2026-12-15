using System;

namespace Crowd.Assistant.Api.Entities
{
    /// <summary>
    /// Mot cuoc tro chuyen voi tro ly (bang conversations). Cac cot busy_until / last_client_message_id / last_question_seq /
    /// last_reply_seq phuc vu GIU LUOT va CHONG GUI TRUNG (ke hoach chatbot 3.1): moi cuoc chi xu ly mot cau mot luc nen
    /// mot cot "cau gan nhat" la du.
    /// </summary>
    public sealed class CuocTroChuyen
    {
        public const int CotVaiTro = 20;
        public const int CotTieuDe = 60;

        public Guid Id { get; set; }

        public Guid UserId { get; set; }

        /// <summary>Vai cua nguoi hoi luc tao cuoc (business / labeler / admin).</summary>
        public string Role { get; set; } = string.Empty;

        /// <summary>Cau hoi dau tien cat 60 ky tu; null khi chua hoi gi.</summary>
        public string? Title { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset LastMessageAt { get; set; }

        /// <summary>So thu tu tin cuoi cung da cap. Tang nguyen tu trong UPDATE ... RETURNING nen khong bao gio cap trung.</summary>
        public int LastSeq { get; set; }

        /// <summary>Dang giu luot toi luc nay (cho model tra loi). Null hoac da qua = nhan duoc cau moi.</summary>
        public DateTimeOffset? BusyUntil { get; set; }

        public Guid? LastClientMessageId { get; set; }

        public int? LastQuestionSeq { get; set; }

        /// <summary>Null = cau hoi do chua co tra loi (lan truoc tro ly ban) → gui lai thi sinh lai cau tra loi.</summary>
        public int? LastReplySeq { get; set; }
    }
}
