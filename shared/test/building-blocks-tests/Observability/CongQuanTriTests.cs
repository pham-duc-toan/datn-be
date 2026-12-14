using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Crowd.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>
    /// UseCrowdOpsPort (cong quan tri cua gateway): co Ops:Port thi /health/* va /metrics CHI tra loi tren cong quan tri, cong nguoi
    /// dung tra 404 cho cac duong do; cong quan tri khong phuc vu API nguoi dung. So theo cong nhan ket noi, khong theo header Host.
    /// Khong cau hinh thi giu hanh vi cu (cac service noi bo).
    /// </summary>
    [Collection("QuanSat")]
    public sealed class CongQuanTriTests
    {
        private static int CongTrong()
        {
            TcpListener nghe = new TcpListener(IPAddress.Loopback, 0);
            nghe.Start();
            int cong = ((IPEndPoint)nghe.LocalEndpoint).Port;
            nghe.Stop();
            return cong;
        }

        private static string Url(int cong, string duong)
        {
            return "http://127.0.0.1:" + cong.ToString(CultureInfo.InvariantCulture) + duong;
        }

        private static async Task<WebApplication> DungAsync(int congNguoiDung, int congQuanTri)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            string urls = Url(congNguoiDung, string.Empty);
            if (congQuanTri > 0)
            {
                urls = urls + ";" + Url(congQuanTri, string.Empty);
                builder.Configuration["Ops:Port"] = congQuanTri.ToString(CultureInfo.InvariantCulture);
            }

            builder.WebHost.UseUrls(urls);
            builder.Logging.ClearProviders();
            builder.Services.AddCrowdObservability(builder.Configuration, "test-svc");

            WebApplication app = builder.Build();
            app.UseCrowdOpsPort(app.Configuration);
            app.MapCrowdOps();
            app.MapGet("/api/thu", (HttpContext context) => "ok");
            await app.StartAsync();
            return app;
        }

        private static async Task<HttpStatusCode> GoiAsync(HttpClient http, string url)
        {
            HttpResponseMessage r = await http.GetAsync(url);
            return r.StatusCode;
        }

        [Fact]
        public async Task Co_cong_quan_tri_thi_duong_van_hanh_chi_tra_loi_tren_cong_do()
        {
            int congNguoiDung = CongTrong();
            int congQuanTri = CongTrong();
            WebApplication app = await DungAsync(congNguoiDung, congQuanTri);
            try
            {
                using (HttpClient http = new HttpClient())
                {
                    // Cong nguoi dung: API van chay, duong van hanh 404.
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congNguoiDung, "/api/thu")));
                    Assert.Equal(HttpStatusCode.NotFound, await GoiAsync(http, Url(congNguoiDung, "/metrics")));
                    Assert.Equal(HttpStatusCode.NotFound, await GoiAsync(http, Url(congNguoiDung, "/health/live")));
                    Assert.Equal(HttpStatusCode.NotFound, await GoiAsync(http, Url(congNguoiDung, "/health/ready")));

                    // Cong quan tri: duong van hanh 200, API nguoi dung 404.
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congQuanTri, "/metrics")));
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congQuanTri, "/health/live")));
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congQuanTri, "/health/ready")));
                    Assert.Equal(HttpStatusCode.NotFound, await GoiAsync(http, Url(congQuanTri, "/api/thu")));
                }
            }
            finally
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }

        [Fact]
        public async Task Gia_header_Host_mang_cong_quan_tri_tren_cong_nguoi_dung_van_404()
        {
            int congNguoiDung = CongTrong();
            int congQuanTri = CongTrong();
            WebApplication app = await DungAsync(congNguoiDung, congQuanTri);
            try
            {
                using (HttpClient http = new HttpClient())
                {
                    HttpRequestMessage yeuCau = new HttpRequestMessage(HttpMethod.Get, Url(congNguoiDung, "/metrics"));
                    yeuCau.Headers.Host = "127.0.0.1:" + congQuanTri.ToString(CultureInfo.InvariantCulture);

                    HttpResponseMessage r = await http.SendAsync(yeuCau);

                    Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
                }
            }
            finally
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }

        [Fact]
        public async Task Khong_cau_hinh_cong_quan_tri_thi_giu_hanh_vi_cu()
        {
            int congNguoiDung = CongTrong();
            WebApplication app = await DungAsync(congNguoiDung, 0);
            try
            {
                using (HttpClient http = new HttpClient())
                {
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congNguoiDung, "/metrics")));
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congNguoiDung, "/health/live")));
                    Assert.Equal(HttpStatusCode.OK, await GoiAsync(http, Url(congNguoiDung, "/api/thu")));
                }
            }
            finally
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
    }
}
