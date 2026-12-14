using System.Net;
using System.Text.Json;
using Crowd.BuildingBlocks.Observability;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>
    /// /health/live va /health/ready theo hop dong docs/giam-sat-va-k8s.md muc 2.1:
    ///   live  — luon 200, KHONG kiem phu thuoc ngoai;
    ///   ready — 200 khi moi phep kiem bat buoc dat; 503 + JSON ngan (ten + ma ly do, khong lo noi dung loi) khi chua san sang.
    /// </summary>
    // Cung mot collection: OpenTelemetry trong host test lang nghe nguon trace toan cuc, test span khong duoc chay song song voi no.
    [Collection("QuanSat")]
    public sealed class CrowdHealthTests
    {
        private static Task<string?> Dat(IServiceProvider sp, CancellationToken ct)
        {
            return Task.FromResult<string?>(null);
        }

        private static Task<string?> Hong(IServiceProvider sp, CancellationToken ct)
        {
            return Task.FromResult<string?>("khong_ket_noi_duoc_db");
        }

        private static async Task<JsonElement> DocJsonAsync(HttpResponseMessage r)
        {
            string chuoi = await r.Content.ReadAsStringAsync();
            return JsonDocument.Parse(chuoi).RootElement.Clone();
        }

        [Fact]
        public async Task Live_luon_200_ke_ca_khi_phep_kiem_san_sang_hong()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdReadyCheck("db", Hong));

            HttpResponseMessage r = await host.Http.GetAsync("/health/live");

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("live", (await DocJsonAsync(r)).GetProperty("status").GetString());
        }

        [Fact]
        public async Task Ready_503_kem_ly_do_khi_phep_kiem_bat_buoc_hong()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdReadyCheck("db", Hong));

            HttpResponseMessage r = await host.Http.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
            JsonElement json = await DocJsonAsync(r);
            Assert.Equal("not_ready", json.GetProperty("status").GetString());
            JsonElement van = json.GetProperty("problems")[0];
            Assert.Equal("db", van.GetProperty("check").GetString());
            Assert.Equal("khong_ket_noi_duoc_db", van.GetProperty("reason").GetString());
        }

        [Fact]
        public async Task Ready_200_khi_moi_phep_kiem_dat()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s =>
            {
                s.AddCrowdReadyCheck("db", Dat);
                s.AddCrowdReadyCheck("warm_up", Dat, true, TimeSpan.Zero);
            });

            HttpResponseMessage r = await host.Http.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            JsonElement json = await DocJsonAsync(r);
            Assert.Equal("ready", json.GetProperty("status").GetString());
            Assert.Equal(0, json.GetProperty("problems").GetArrayLength());
        }

        [Fact]
        public async Task Ready_van_200_nhung_bao_degraded_khi_chi_broker_hong()
        {
            // Broker sap: outbox giu tin, gate giu stream → pod van phuc vu duoc (mac dinh Health:BrokerRequired = false).
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s =>
            {
                s.AddCrowdReadyCheck("db", Dat);
                s.AddCrowdReadyCheck("rabbitmq", Hong, false);
            });

            HttpResponseMessage r = await host.Http.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            JsonElement json = await DocJsonAsync(r);
            Assert.Equal("degraded", json.GetProperty("status").GetString());
            Assert.Equal("rabbitmq", json.GetProperty("problems")[0].GetProperty("check").GetString());
        }

        [Fact]
        public async Task Ready_khong_lo_noi_dung_exception()
        {
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdReadyCheck(
                "db",
                (sp, ct) => throw new InvalidOperationException("Host=db;Password=mat_khau_bi_mat")));

            HttpResponseMessage r = await host.Http.GetAsync("/health/ready");
            string than = await r.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
            Assert.DoesNotContain("mat_khau_bi_mat", than);
            Assert.Contains("loi_khi_kiem_tra", than);
        }

        [Fact]
        public async Task Ready_503_khi_phep_kiem_treo_qua_han()
        {
            // Phep kiem khong ton trong token (vd goi thu vien cu) van bi cat sau HanMotPhepKiem (2 giay).
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdReadyCheck(
                "db",
                async (sp, ct) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), CancellationToken.None);
                    return null;
                }));

            DateTime bat = DateTime.UtcNow;
            HttpResponseMessage r = await host.Http.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
            Assert.True(DateTime.UtcNow - bat < TimeSpan.FromSeconds(10));
            Assert.Contains("qua_han_kiem_tra", await r.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Phep_kiem_ngoai_duoc_giu_ket_qua_vai_giay_de_probe_khong_don_xuong_db()
        {
            int soLanGoi = 0;
            await using OpsTestHost host = await OpsTestHost.BatDauAsync(s => s.AddCrowdReadyCheck(
                "db",
                (sp, ct) =>
                {
                    Interlocked.Increment(ref soLanGoi);
                    return Task.FromResult<string?>(null);
                }));

            for (int i = 0; i < 5; i++)
            {
                HttpResponseMessage r = await host.Http.GetAsync("/health/ready");
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            Assert.Equal(1, soLanGoi);
        }

        [Fact]
        public void LaDuongVanHanh_nhan_ra_health_va_metrics_khong_nhan_duong_nghiep_vu()
        {
            Assert.True(CrowdHealth.LaDuongVanHanh(new Microsoft.AspNetCore.Http.PathString("/health/ready")));
            Assert.True(CrowdHealth.LaDuongVanHanh(new Microsoft.AspNetCore.Http.PathString("/metrics")));
            Assert.False(CrowdHealth.LaDuongVanHanh(new Microsoft.AspNetCore.Http.PathString("/projects/health")));
            Assert.False(CrowdHealth.LaDuongVanHanh(new Microsoft.AspNetCore.Http.PathString("/healthy-food")));
        }
    }
}
