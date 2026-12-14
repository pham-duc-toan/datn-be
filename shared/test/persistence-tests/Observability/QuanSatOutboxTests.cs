using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Persistence.Tests.Observability
{
    /// <summary>
    /// Quan sat cua outbox + san sang cua service (docs/giam-sat-va-k8s.md muc 2.1, 2.2, 2.3):
    ///   - crowd_outbox_pending / crowd_outbox_oldest_age_seconds trong /metrics;
    ///   - DB sap → /health/ready 503 con /health/live van 200; broker sap chi "degraded";
    ///   - dong outbox mang traceparent cua request, header tin RabbitMQ mang traceparent cua span gui.
    /// </summary>
    // Cung collection voi cac test OpenTelemetry khac: nguon trace / Meter la toan cuc, khong chay song song.
    [Collection("QuanSat")]
    public sealed class QuanSatOutboxTests
    {
        /// <summary>DbContext toi thieu co bang outbox + processed_events nhu moi service.</summary>
        private sealed class DbThu : DbContext
        {
            public DbThu(DbContextOptions<DbThu> options)
                : base(options)
            {
            }

            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
                modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
            }
        }

        private sealed class ThongKeGia : IOutboxThongKe
        {
            public Task<long> DocSoDongChoGuiAsync(CancellationToken ct)
            {
                return Task.FromResult(12L);
            }

            public Task<long> DocTuoiDongCuNhatAsync(CancellationToken ct)
            {
                return Task.FromResult(340L);
            }
        }

        private sealed record SuKienThu : IEventPayload
        {
            public static string EventType => "attempt.submitted";

            public static int Version => 1;

            public required Guid AttemptId { get; init; }
        }

        private static async Task<(WebApplication App, HttpClient Http)> BatDauAsync(Action<IServiceCollection>? sauAddOutbox, int congRabbit)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "RabbitMq:Host", "127.0.0.1" },
                { "RabbitMq:Port", congRabbit.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            });

            // Postgres khong co that o cong 1: moi ket noi that bai ngay.
            builder.Services.AddDbContext<DbThu>(o => o.UseNpgsql(
                "Host=127.0.0.1;Port=1;Database=x;Username=u;Password=p;Timeout=2;Command Timeout=2;Pooling=false"));
            builder.Services.AddCrowdObservability(builder.Configuration, "test-svc");
            builder.Services.AddOutbox<DbThu>(builder.Configuration);

            // Chi giu worker so lieu (dang ky bang factory); bo dispatcher + don dep (dang ky theo kieu) de test khong goi DB that.
            List<ServiceDescriptor> workerKieu = builder.Services
                .Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType != null)
                .ToList();
            foreach (ServiceDescriptor d in workerKieu)
            {
                builder.Services.Remove(d);
            }

            if (sauAddOutbox != null)
            {
                sauAddOutbox(builder.Services);
            }

            WebApplication app = builder.Build();
            app.MapCrowdOps();
            await app.StartAsync();
            HttpClient http = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(30) };
            return (app, http);
        }

        [Fact]
        public async Task Db_sap_thi_ready_503_con_live_van_200()
        {
            (WebApplication app, HttpClient http) = await BatDauAsync(null, 1);
            try
            {
                HttpResponseMessage live = await http.GetAsync("/health/live");
                HttpResponseMessage ready = await http.GetAsync("/health/ready");
                string than = await ready.Content.ReadAsStringAsync();

                Assert.Equal(HttpStatusCode.OK, live.StatusCode);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
                JsonElement json = JsonDocument.Parse(than).RootElement;
                Assert.Equal("not_ready", json.GetProperty("status").GetString());
                string[] hong = json.GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("check").GetString()!).ToArray();
                Assert.Contains("db", hong);
                Assert.Contains("rabbitmq", hong);

                // Chi tiet loi (host, mat khau trong chuoi ket noi) khong lot ra ngoai.
                Assert.DoesNotContain("Password", than);
                Assert.DoesNotContain("127.0.0.1", than);
            }
            finally
            {
                http.Dispose();
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }

        [Fact]
        public async Task Metrics_co_crowd_outbox_pending_va_crowd_outbox_oldest_age_seconds()
        {
            (WebApplication app, HttpClient http) = await BatDauAsync(s => s.Replace(ServiceDescriptor.Scoped<IOutboxThongKe, ThongKeGia>()), 1);
            try
            {
                // Worker nap ngay luc khoi dong, roi theo chu ky: cho toi da vai giay de co diem do dau tien.
                string metrics = string.Empty;
                for (int i = 0; i < 100 && !metrics.Contains("crowd_outbox_oldest_age_seconds{"); i++)
                {
                    await Task.Delay(100);
                    metrics = await http.GetStringAsync("/metrics");
                }

                string[] dong = metrics.Split('\n');
                Assert.Contains(dong, d => d.StartsWith("crowd_outbox_pending{", StringComparison.Ordinal) && d.EndsWith(" 12", StringComparison.Ordinal));
                Assert.Contains(dong, d => d.StartsWith("crowd_outbox_oldest_age_seconds{", StringComparison.Ordinal) && d.EndsWith(" 340", StringComparison.Ordinal));
            }
            finally
            {
                http.Dispose();
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }

        [Fact]
        public void Dong_outbox_luu_traceparent_cua_request_dang_chay()
        {
            using ActivitySource nguon = new ActivitySource("Crowd.Tests.Outbox");
            using ActivityListener listener = new ActivityListener
            {
                ShouldListenTo = n => n.Name == "Crowd.Tests.Outbox",
                Sample = (ref ActivityCreationOptions<ActivityContext> o) => ActivitySamplingResult.AllDataAndRecorded,
            };
            ActivitySource.AddActivityListener(listener);
            EventEnvelope<SuKienThu> envelope = EventEnvelope.Create("project-svc", Guid.CreateVersion7(), new SuKienThu { AttemptId = Guid.CreateVersion7() });

            OutboxMessage trongRequest;
            string? mong;
            using (Activity? request = nguon.StartActivity("POST /attempts"))
            {
                Assert.NotNull(request);
                mong = request!.Id;
                trongRequest = OutboxMessage.From(envelope);
            }

            Activity.Current = null;
            OutboxMessage ngoaiRequest = OutboxMessage.From(envelope);

            Assert.Equal(mong, trongRequest.TraceParent);
            Assert.Null(ngoaiRequest.TraceParent);
        }

        [Fact]
        public void Header_tin_RabbitMQ_mang_traceparent_gui_va_khong_co_thi_khong_them_header()
        {
            EventEnvelope<SuKienThu> envelope = EventEnvelope.Create("project-svc", Guid.CreateVersion7(), new SuKienThu { AttemptId = Guid.CreateVersion7() });
            OutboxMessage dong = OutboxMessage.From(envelope);
            string tp = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

            RabbitMQ.Client.BasicProperties co = RabbitMqOutboxPublisher.TaoThuocTinh(dong, tp);
            RabbitMQ.Client.BasicProperties khong = RabbitMqOutboxPublisher.TaoThuocTinh(dong, null);

            Assert.Equal(tp, TraceContext.DocTraceParent(co.Headers));
            Assert.True(co.Persistent);
            Assert.Equal(dong.CorrelationId.ToString(), co.CorrelationId);
            Assert.Null(khong.Headers);
        }
    }
}
