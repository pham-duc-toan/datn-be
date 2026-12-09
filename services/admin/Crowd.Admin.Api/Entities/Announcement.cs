using System;

namespace Crowd.Admin.Api.Entities
{
    /// <summary>Thong bao toan he thong admin da gui (FM-09).</summary>
    public sealed class Announcement
    {
        public const int DoDaiTieuDeToiDa = 200;
        public const int DoDaiNoiDungToiDa = 2000;

        private Announcement()
        {
            Title = string.Empty;
            Body = string.Empty;
            Audience = string.Empty;
        }

        public Guid Id { get; private set; }

        public string Title { get; private set; }

        public string Body { get; private set; }

        /// <summary>all | business | labeler | sharer</summary>
        public string Audience { get; private set; }

        public bool SendEmail { get; private set; }

        public Guid CreatedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public static Announcement Tao(string title, string body, string audience, bool sendEmail, Guid createdBy, DateTimeOffset luc)
        {
            Announcement a = new Announcement();
            a.Id = Guid.CreateVersion7();
            a.Title = title;
            a.Body = body;
            a.Audience = audience;
            a.SendEmail = sendEmail;
            a.CreatedBy = createdBy;
            a.CreatedAt = luc;
            return a;
        }
    }
}
