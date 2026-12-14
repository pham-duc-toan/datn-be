using System.Net;
using Crowd.BuildingBlocks.Observability;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>
    /// GET /metrics co dung ten so lieu trong hop dong (docs/giam-sat-va-k8s.md muc 2.2): chuan ky thuat (HTTP, runtime, process)
    /// va so lieu nghiep vu crowd_*.
    /// </summary>
    // Cung mot collection: OpenTelemetry trong host test lang nghe nguon trace toan cuc, test span khong duoc chay song song voi no.
    [Collection("QuanSat")]
    public sealed class MetricsEndpointTests
    {
        private static async Task<string> LayMetricsAsync(OpsTestHost host)
        {
            HttpResponseMessage r = await host.Http.GetAsync("/metrics");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return await r.Content.ReadAsStringAsync();
        }

        [Fact]
        public async Task Metrics_co_so_lieu_http_server_va_runtime_va_process()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => { });

            // Mot request that de so lieu HTTP server co diem do.
            Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/health/live")).StatusCode);
            string metrics = await LayMetricsAsync(host);

            Assert.Contains("http_server_request_duration_seconds_bucket", metrics);
            Assert.Contains("http_response_status_code=\"200\"", metrics);
            Assert.Contains("dotnet_gc_collections_total", metrics);
            Assert.Contains("http_client_request_duration_seconds", metrics);
            Assert.Contains("process_cpu_time_seconds_total", metrics);
            Assert.Contains("service_name=\"test-svc\"", metrics);
        }

        [Fact]
        public async Task Metrics_co_crowd_event_consumed_total_theo_event_va_result()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => { });

            CrowdTelemetry.GhiEventDaNhan("project.graded", CrowdTelemetry.KetQuaOk);
            CrowdTelemetry.GhiEventDaNhan("project.graded", CrowdTelemetry.KetQuaOk);
            CrowdTelemetry.GhiEventDaNhan("project.graded", CrowdTelemetry.KetQuaRetry);
            CrowdTelemetry.GhiEventDaNhan("user.blocked", CrowdTelemetry.KetQuaDead);
            string metrics = await LayMetricsAsync(host);

            Assert.Contains("crowd_event_consumed_total", metrics);
            Assert.Contains("event=\"project.graded\"", metrics);
            Assert.Contains("result=\"ok\"", metrics);
            Assert.Contains("result=\"retry\"", metrics);
            Assert.Contains("event=\"user.blocked\"", metrics);
            Assert.Contains("result=\"dead\"", metrics);
        }

        [Fact]
        public async Task Metrics_khong_co_nhan_id_tho()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => { });
            string id = Guid.NewGuid().ToString("D");
            await host.Http.GetAsync("/health/live?projectId=" + id);

            string metrics = await LayMetricsAsync(host);

            Assert.DoesNotContain(id, metrics);
        }

        [Fact]
        public async Task Gauge_doc_theo_chu_ky_hien_ten_dung_trong_metrics()
        {
            DocGauge doc = (sp, ct) => Task.FromResult<IReadOnlyList<GiaTriGauge>>(new List<GiaTriGauge>
            {
                new GiaTriGauge("ledger", 3),
                new GiaTriGauge("payment", 0),
            });
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdGauge(
                "crowd.reconciliation.mismatch_days", "mo ta", "{day}", "kind", doc, TimeSpan.FromMilliseconds(100)));

            // Worker doc ngay luc khoi dong; cho toi da vai giay de co diem do dau tien.
            string metrics = string.Empty;
            for (int i = 0; i < 50 && !metrics.Contains("crowd_reconciliation_mismatch_days"); i++)
            {
                await Task.Delay(100);
                metrics = await LayMetricsAsync(host);
            }

            Assert.Contains("crowd_reconciliation_mismatch_days{", metrics);
            Assert.Contains("kind=\"ledger\"", metrics);
            Assert.Contains("kind=\"payment\"", metrics);
        }

        [Fact]
        public async Task Gauge_chua_doc_duoc_lan_nao_thi_chua_co_diem_do_khong_bao_0_gia()
        {
            DocGauge hong = (sp, ct) => throw new InvalidOperationException("db chua len");
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdGauge(
                "crowd.test.chua_doc", "mo ta", "{job}", null, hong, TimeSpan.FromMilliseconds(100)));

            await Task.Delay(400);
            string metrics = await LayMetricsAsync(host);

            // Duong chu thich (# TYPE / # HELP) co the con, nhung KHONG duoc co dong diem do nao.
            string[] dongDiemDo = metrics.Split('\n').Where(d => d.StartsWith("crowd_test_chua_doc", StringComparison.Ordinal)).ToArray();
            Assert.Empty(dongDiemDo);
        }

        [Fact]
        public async Task Gauge_khong_doc_kho_luc_scrape()
        {
            int soLanDoc = 0;
            DocGauge doc = (sp, ct) =>
            {
                Interlocked.Increment(ref soLanDoc);
                return Task.FromResult<IReadOnlyList<GiaTriGauge>>(new List<GiaTriGauge> { new GiaTriGauge(null, 7) });
            };
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdGauge(
                "crowd.test.dem_lan_doc", "mo ta", "{job}", null, doc, TimeSpan.FromMinutes(10)));
            for (int i = 0; i < 50 && soLanDoc == 0; i++)
            {
                await Task.Delay(50);
            }

            for (int i = 0; i < 20; i++)
            {
                await LayMetricsAsync(host);
            }

            Assert.Equal(1, soLanDoc);
        }
    }
}
