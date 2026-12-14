using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Crowd.Gateway.Tests
{
    /// <summary>
    /// Duong van hanh cua gateway (docs/giam-sat-va-k8s.md muc 2.1): /health/live, /health/ready, /metrics chi tra loi o CHINH gateway;
    /// bang dinh tuyen Ocelot khong chuyen tiep /health, /metrics cua service nao ra ngoai.
    /// </summary>
    public sealed class DuongVanHanhTests
    {
        private static readonly string[] DuongCam = new string[] { "/health", "/metrics" };

        private static List<(string Len, string Xuong)> DocBangDinhTuyen()
        {
            string duongDan = Path.Combine(AppContext.BaseDirectory, "ocelot.json");
            JsonDocumentOptions tuyChon = new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            using (JsonDocument tep = JsonDocument.Parse(File.ReadAllText(duongDan), tuyChon))
            {
                List<(string, string)> ds = new List<(string, string)>();
                foreach (JsonElement r in tep.RootElement.GetProperty("Routes").EnumerateArray())
                {
                    ds.Add((r.GetProperty("UpstreamPathTemplate").GetString()!, r.GetProperty("DownstreamPathTemplate").GetString()!));
                }

                return ds;
            }
        }

        [Fact]
        public void Bang_dinh_tuyen_khong_chuyen_tiep_health_hay_metrics_cua_service_nao()
        {
            List<(string Len, string Xuong)> bang = DocBangDinhTuyen();

            Assert.NotEmpty(bang);
            foreach ((string len, string xuong) in bang)
            {
                foreach (string cam in DuongCam)
                {
                    Assert.False(len.StartsWith(cam, StringComparison.OrdinalIgnoreCase), "Upstream " + len + " khop duong van hanh " + cam);
                    Assert.False(xuong.StartsWith(cam, StringComparison.OrdinalIgnoreCase), "Downstream " + xuong + " tro toi duong van hanh " + cam);
                }

                // Mau bat dau bang tham so ("/{everything}") se khop MOI duong dan, ke ca /health va /metrics.
                Assert.False(len.StartsWith("/{", StringComparison.Ordinal), "Upstream " + len + " bat chap moi duong dan");
            }
        }

        [Fact]
        public async Task Endpoint_van_hanh_chay_truoc_khau_cuoi_nhu_Ocelot_khong_goi_tiep()
        {
            // Dung dung thu tu cua Program.cs gateway: UseRouting + UseEndpoints(MapCrowdOps) roi moi toi khau cuoi (Ocelot) —
            // khau cuoi o day tra 404 giong Ocelot khi khong khop route.
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddCrowdObservability(builder.Configuration, "gateway");
            WebApplication app = builder.Build();
            app.UseRouting();
#pragma warning disable ASP0014
            app.UseEndpoints(endpoints => endpoints.MapCrowdOps());
#pragma warning restore ASP0014
            app.Run(context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
            await app.StartAsync();
            try
            {
                using (HttpClient http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) })
                {
                    Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health/live")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health/ready")).StatusCode);
                    Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/metrics")).StatusCode);

                    // Duong khac van di tiep toi khau cuoi.
                    Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/projects/abc")).StatusCode);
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
