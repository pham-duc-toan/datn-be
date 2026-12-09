using System;
using System.Collections.Generic;
using Crowd.BuildingBlocks.RequestLog;
using Crowd.Notification.Api.Services;
using Microsoft.Extensions.Options;

namespace Crowd.Notification.Tests
{
    /// <summary>Moi thu gui qua SMTP la mot ban ghi lich su request chieu "ra" (kien truc 3.56, dinh dang 3.57).</summary>
    public sealed class GhiLichSuEmailTests
    {
        [Fact]
        public void Ban_ghi_thu_giu_nguyen_noi_dung_va_nguoi_nhan()
        {
            SmtpOptions o = new SmtpOptions { Host = "mailpit", Port = 1025 };
            SmtpGuiEmail gui = new SmtpGuiEmail(Options.Create(o), new KhongGhiRequest());

            BanGhiRequest b = gui.BanGhi("no-reply@crowd.local", "an@vd.vn", "Nguyễn An", "Đặt lại mật khẩu",
                "Mở link: https://crowd.local/dat-lai?token=bi-mat");

            Assert.Equal(ChieuRequest.Ra, b.Direction);
            Assert.Equal(GiaoThuc.Smtp, b.Request.Protocol);
            Assert.Equal("notification", b.Request.From);
            Assert.Equal("mailpit:1025", b.Request.To);
            Assert.Equal("SEND", b.Request.Method);
            Assert.Equal(LoaiBody.VanBan, b.Request.Body.Kind);
            Assert.Equal("Mở link: https://crowd.local/dat-lai?token=bi-mat", b.Request.Body.Text);
            List<string> ten = new List<string>();
            foreach (string[] h in b.Request.Headers)
            {
                ten.Add(h[0]);
            }

            Assert.Equal("From|To|Subject|Content-Type", string.Join("|", ten));
            Assert.Equal("Nguyễn An <an@vd.vn>", b.Request.Headers[1][1]);
            Assert.Equal("Đặt lại mật khẩu", b.Request.Headers[2][1]);
        }
    }
}
