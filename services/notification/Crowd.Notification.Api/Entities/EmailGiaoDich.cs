using System;

namespace Crowd.Notification.Api.Entities
{
    /// <summary>
    /// Email GIAO DICH (xac thuc email, dat lai mat khau): chi gui email, KHONG thanh thong bao trong ung
    /// dung (link chua ma mot lan — hien trong ung dung la vo nghia va lo ma). Dia chi lay thang tu event
    /// (tai khoan vua dang ky co the chua co trong bang lien he).
    /// Noi dung GIU NGUYEN sau khi gui hay bo (kien truc 3.56): bang chung de tra lai da gui gi cho ai.
    /// </summary>
    public sealed class EmailGiaoDich
    {
        private EmailGiaoDich()
        {
            ToEmail = string.Empty;
            DisplayName = string.Empty;
            Subject = string.Empty;
            Body = string.Empty;
        }

        public Guid Id { get; private set; }

        public Guid UserId { get; private set; }

        public string ToEmail { get; private set; }

        public string DisplayName { get; private set; }

        public string Subject { get; private set; }

        public string Body { get; private set; }

        public EmailState State { get; private set; }

        public int Attempts { get; private set; }

        public DateTimeOffset? NextAt { get; private set; }

        public DateTimeOffset? SentAt { get; private set; }

        public string? Error { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public static EmailGiaoDich Tao(Guid userId, string toEmail, string displayName, string subject, string body, DateTimeOffset luc)
        {
            EmailGiaoDich e = new EmailGiaoDich();
            e.Id = Guid.CreateVersion7();
            e.UserId = userId;
            e.ToEmail = toEmail;
            e.DisplayName = displayName;
            e.Subject = subject;
            e.Body = body;
            e.State = EmailState.Pending;
            e.NextAt = luc;
            e.CreatedAt = luc;
            return e;
        }

        /// <summary>Nhu <see cref="Tao"/> nhung id do nguoi goi dat (khoa tat dinh cua ca) — chong gui trung ben vung (3.74).</summary>
        public static EmailGiaoDich TaoVoiId(Guid id, Guid userId, string toEmail, string displayName, string subject, string body, DateTimeOffset luc)
        {
            EmailGiaoDich e = Tao(userId, toEmail, displayName, subject, body, luc);
            e.Id = id;
            return e;
        }

        /// <summary>Nhan de gui: day next_at ra tuong lai (han thue), commit ngay truoc khi goi SMTP — xem ThongBao.GiuCho.</summary>
        public void GiuCho(DateTimeOffset den)
        {
            if (State == EmailState.Pending)
            {
                NextAt = den;
            }
        }

        /// <summary>Pod dung giua lo: tra email chua gui ve hang cho ngay.</summary>
        public void TraLaiCho(DateTimeOffset luc)
        {
            if (State == EmailState.Pending)
            {
                NextAt = luc;
            }
        }

        public void DaGui(DateTimeOffset luc)
        {
            State = EmailState.Sent;
            SentAt = luc;
            NextAt = null;
            Error = null;
            Attempts = Attempts + 1;
        }

        /// <summary>Loi SMTP: hen gui lai (cung backoff voi thong bao), qua so lan thi bo (giu noi dung).</summary>
        public void GuiLoi(string loi, int soLanToiDa, DateTimeOffset luc)
        {
            Attempts = Attempts + 1;
            Error = loi.Length > 500 ? loi.Substring(0, 500) : loi;
            if (Attempts >= soLanToiDa)
            {
                State = EmailState.Failed;
                NextAt = null;
            }
            else
            {
                NextAt = luc + ThongBao.ThoiGianChoGuiLai(Attempts);
            }
        }
    }
}
