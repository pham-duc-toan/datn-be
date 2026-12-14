using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Gateway.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Crowd.Gateway.Tests
{
    /// <summary>Thong bao gateway tra cho nguoi dung phai co dau tieng Viet (chu nguoi dung thay); chu thich code giu khong dau.</summary>
    public sealed class ThongBaoCoDauTests
    {
        [Fact]
        public async Task Thong_bao_429_co_dau_va_van_giu_ma_loi_va_Retry_After()
        {
            DefaultHttpContext ctx = new DefaultHttpContext();
            using (MemoryStream than = new MemoryStream())
            {
                ctx.Response.Body = than;
                await GioiHanTanSuat.GhiTuChoiAsync(ctx, TimeSpan.FromSeconds(2.2), CancellationToken.None);

                Assert.Equal(StatusCodes.Status429TooManyRequests, ctx.Response.StatusCode);
                Assert.Equal("3", ctx.Response.Headers.RetryAfter.ToString());
                Assert.Equal("application/problem+json", ctx.Response.ContentType);

                than.Position = 0;
                using (JsonDocument doc = JsonDocument.Parse(than))
                {
                    Assert.Equal("qua_nhieu_yeu_cau", doc.RootElement.GetProperty("code").GetString());
                    Assert.Equal("Gửi quá nhiều yêu cầu — thử lại sau ít giây.", doc.RootElement.GetProperty("detail").GetString());
                }
            }
        }
    }
}
