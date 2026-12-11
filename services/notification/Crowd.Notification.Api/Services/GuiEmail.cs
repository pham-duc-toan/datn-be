using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.RequestLog;
using Microsoft.Extensions.Options;

namespace Crowd.Notification.Api.Services
{
    /// <summary>Cau hinh SMTP (muc "Smtp"). Dev / demo: Mailpit (localhost:1025, xem thu tai :8025).</summary>
    public sealed class SmtpOptions
    {
        public const string SectionName = "Smtp";

        public string Host { get; set; } = "localhost";

        public int Port { get; set; } = 1025;

        public bool EnableSsl { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;
    }

    /// <summary>Gui MOT email. Tach interface de test thay bang ban gia.</summary>
    public interface IGuiEmail
    {
        Task GuiAsync(string tu, string den, string tenNguoiNhan, string tieuDe, string noiDung, CancellationToken ct);
    }

    /// <summary>
    /// Gui qua SMTP. Moi lan gui la MOT ban ghi lich su request chieu "ra" (kien truc 3.56, giao thuc "smtp"): ben nhan =
    /// may chu SMTP, header = From / To / Subject, body = NGUYEN noi dung thu; 250 = may chu nhan thu, 0 + loi = khong gui
    /// duoc. Bang chung da gui gi cho ai, khong phu thuoc nhat ky cua nha cung cap email.
    /// </summary>
    public sealed class SmtpGuiEmail : IGuiEmail
    {
        private readonly SmtpOptions _options;
        private readonly IGhiRequest _ghi;

        public SmtpGuiEmail(IOptions<SmtpOptions> options, IGhiRequest ghi)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (ghi == null)
            {
                throw new ArgumentNullException(nameof(ghi));
            }

            _options = options.Value;
            _ghi = ghi;
        }

        public async Task GuiAsync(string tu, string den, string tenNguoiNhan, string tieuDe, string noiDung, CancellationToken ct)
        {
            using (MailMessage thu = new MailMessage())
            using (SmtpClient smtp = new SmtpClient(_options.Host, _options.Port))
            {
                thu.From = new MailAddress(tu);
                thu.To.Add(new MailAddress(den, tenNguoiNhan));
                thu.Subject = tieuDe;
                thu.Body = noiDung;
                thu.IsBodyHtml = false;
                thu.BodyEncoding = System.Text.Encoding.UTF8;
                thu.SubjectEncoding = System.Text.Encoding.UTF8;

                smtp.EnableSsl = _options.EnableSsl;
                if (!string.IsNullOrEmpty(_options.UserName))
                {
                    smtp.Credentials = new NetworkCredential(_options.UserName, _options.Password);
                }

                BanGhiRequest b = BanGhi(tu, den, tenNguoiNhan, tieuDe, noiDung);
                Stopwatch dongHo = Stopwatch.StartNew();
                try
                {
                    await smtp.SendMailAsync(thu, ct);
                    b.Response.Status = 250;
                }
                catch (Exception ex)
                {
                    b.Response.Error = ex.GetType().Name + ": " + ex.Message;
                    throw;
                }
                finally
                {
                    b.Response.DurationMs = dongHo.ElapsedMilliseconds;
                    _ghi.Ghi(b);
                }
            }
        }

        /// <summary>Ban ghi lich su cua mot thu (chua co ket qua gui). Ham thuan — test duoc.</summary>
        public BanGhiRequest BanGhi(string tu, string den, string tenNguoiNhan, string tieuDe, string noiDung)
        {
            BanGhiRequest b = new BanGhiRequest();
            b.TimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            b.Direction = ChieuRequest.Ra;
            b.Request.Protocol = GiaoThuc.Smtp;
            b.Request.Service = "notification";
            b.Request.From = "notification";
            b.Request.To = _options.Host + ":" + _options.Port;
            b.Request.Method = "SEND";
            b.Request.Url = "smtp://" + _options.Host + ":" + _options.Port;
            List<KeyValuePair<string, string>> h = new List<KeyValuePair<string, string>>();
            h.Add(new KeyValuePair<string, string>("From", tu));
            h.Add(new KeyValuePair<string, string>("To", string.IsNullOrEmpty(tenNguoiNhan) ? "<" + den + ">" : tenNguoiNhan + " <" + den + ">"));
            h.Add(new KeyValuePair<string, string>("Subject", tieuDe));
            h.Add(new KeyValuePair<string, string>("Content-Type", "text/plain; charset=utf-8"));
            b.Request.Headers = HeaderJson.Tu(h);
            b.Request.ContentType = "text/plain; charset=utf-8";
            b.Request.Body = NoiDungBody.Tu(BoGomBody.Doc(b.Request.ContentType, System.Text.Encoding.UTF8.GetBytes(noiDung)));
            return b;
        }
    }
}
