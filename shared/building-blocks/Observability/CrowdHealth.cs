using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// Mot phep kiem "san sang". Tra null = on; tra chuoi = ma ly do ngan (vd "khong_ket_noi_duoc_db") — ma nay duoc in ra
    /// JSON cua /health/ready, nen KHONG dua noi dung exception hay chuoi ket noi vao.
    /// </summary>
    public delegate Task<string?> KiemTraSan(IServiceProvider dichVu, CancellationToken ct);

    /// <summary>
    /// Kiem tra song / san sang theo hop dong chung (docs/giam-sat-va-k8s.md muc 2.1):
    ///   GET /health/live  — luon 200 khi tien trinh con chay, KHONG kiem phu thuoc ngoai (DB sap khong duoc lam pod bi giet).
    ///   GET /health/ready — 200 khi moi phep kiem "ready" dat; 503 + JSON ngan khi chua san sang.
    ///
    /// Phep kiem "bat buoc" (DB, warm-up) loi → 503. Phep kiem "khong bat buoc" (broker) loi → van 200 nhung trang thai
    /// "degraded" kem ly do, vi he thong chiu duoc broker sap tam (outbox giu tin, gate giu stream) — keo ca pod ra khoi
    /// load balancer chi vi broker chop tat se bien su co nho thanh su co toan he thong.
    /// </summary>
    public static class CrowdHealth
    {
        public const string TagSanSang = "ready";

        /// <summary>Qua thoi gian nay ma phep kiem chua xong = khong dat.</summary>
        public static readonly TimeSpan HanMotPhepKiem = TimeSpan.FromSeconds(2);

        /// <summary>Giu ket qua phep kiem ngoai (DB, broker) ngan nay de nhieu probe lien tiep khong don xuong DB.</summary>
        public static readonly TimeSpan GiuKetQua = TimeSpan.FromSeconds(2);

        /// <summary>
        /// Them mot phep kiem vao /health/ready.
        /// </summary>
        /// <param name="ten">Ten ngan, vd "db", "rabbitmq", "warm_up".</param>
        /// <param name="kiem">Phep kiem (chay trong scope rieng cua lan goi).</param>
        /// <param name="batBuoc">true: loi → 503; false: loi → "degraded" (van 200).</param>
        /// <param name="giu">Thoi gian giu ket qua; null = <see cref="GiuKetQua"/>; TimeSpan.Zero = khong giu (phep kiem trong RAM).</param>
        public static IServiceCollection AddCrowdReadyCheck(
            this IServiceCollection services,
            string ten,
            KiemTraSan kiem,
            bool batBuoc = true,
            TimeSpan? giu = null)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (string.IsNullOrWhiteSpace(ten))
            {
                throw new ArgumentException("ten phep kiem khong duoc rong", nameof(ten));
            }

            if (kiem == null)
            {
                throw new ArgumentNullException(nameof(kiem));
            }

            // Bo nho ket qua dung chung cho moi lan chay (health check duoc dung moi moi lan goi).
            PhepKiemCoGiu phep = new PhepKiemCoGiu(kiem, giu ?? GiuKetQua);
            HealthStatus khiLoi = batBuoc ? HealthStatus.Unhealthy : HealthStatus.Degraded;

            services.AddHealthChecks().Add(new HealthCheckRegistration(
                ten,
                sp => new KiemTraSanCheck(sp, phep, khiLoi),
                khiLoi,
                new[] { TagSanSang },
                HanMotPhepKiem));
            return services;
        }

        /// <summary>
        /// Map /health/live, /health/ready va /metrics. Goi MOT lan o cuoi Program.cs cua moi service .NET.
        ///
        /// Map thang thay vi Controller: day la endpoint ha tang cua thu vien chuan (HealthChecks, bo xuat Prometheus), khong
        /// phai endpoint nghiep vu; moi service dung chung mot dinh nghia duy nhat thay vi chep mot Controller vao 10 noi.
        /// </summary>
        public static IEndpointRouteBuilder MapCrowdOps(this IEndpointRouteBuilder endpoints)
        {
            if (endpoints == null)
            {
                throw new ArgumentNullException(nameof(endpoints));
            }

            endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = KhongKiemGi,
                ResponseWriter = VietSong,
                AllowCachingResponses = false,
            }).AllowAnonymous();

            HealthCheckOptions sanSang = new HealthCheckOptions
            {
                Predicate = LaPhepKiemSanSang,
                ResponseWriter = VietSanSang,
                AllowCachingResponses = false,
            };
            sanSang.ResultStatusCodes[HealthStatus.Healthy] = StatusCodes.Status200OK;
            sanSang.ResultStatusCodes[HealthStatus.Degraded] = StatusCodes.Status200OK;
            sanSang.ResultStatusCodes[HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable;
            endpoints.MapHealthChecks("/health/ready", sanSang).AllowAnonymous();

            endpoints.MapPrometheusScrapingEndpoint("/metrics").AllowAnonymous();
            return endpoints;
        }

        /// <summary>
        /// Cong quan tri rieng — dung cho service mo cong ra nguoi dung (gateway). Co cau hinh Ops:Port thi /health/* va /metrics
        /// CHI tra loi tren cong do; cong nguoi dung tra 404 cho cac duong nay, va cong quan tri khong phuc vu duong nao khac.
        /// So theo cong nhan ket noi (Connection.LocalPort), KHONG theo header Host (khach tu dat Host gia duoc). Khong cau hinh
        /// thi khong lam gi: service noi bo khong mo cong ra ngoai, /metrics nam chung cong HTTP nhu cu.
        /// Vi sao: /metrics cua gateway lo luu luong, duong API va ma loi cua ca he thong cho bat ky ai; /health/ready lo ten phu thuoc.
        /// Goi TRUOC moi middleware khac (sau UseForwardedHeaders) de duong van hanh tren cong nguoi dung khong toi duoc dau.
        /// </summary>
        public static IApplicationBuilder UseCrowdOpsPort(this IApplicationBuilder app, IConfiguration cauHinh)
        {
            if (app == null)
            {
                throw new ArgumentNullException(nameof(app));
            }

            if (cauHinh == null)
            {
                throw new ArgumentNullException(nameof(cauHinh));
            }

            int congQuanTri = cauHinh.GetValue<int>("Ops:Port");
            if (congQuanTri <= 0)
            {
                return app;
            }

            app.Use(async (HttpContext context, Func<Task> tiep) =>
            {
                bool laCongQuanTri = context.Connection.LocalPort == congQuanTri;
                bool laDuongVanHanh = LaDuongVanHanh(context.Request.Path);
                if (laCongQuanTri != laDuongVanHanh)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await tiep();
            });
            return app;
        }

        /// <summary>true neu duong dan la duong van hanh (kubelet / Prometheus goi) — khong ghi lich su, khong lay mau trace.</summary>
        public static bool LaDuongVanHanh(PathString duongDan)
        {
            return duongDan.StartsWithSegments("/health") || duongDan.StartsWithSegments("/metrics");
        }

        private static bool KhongKiemGi(HealthCheckRegistration r)
        {
            return false;
        }

        private static bool LaPhepKiemSanSang(HealthCheckRegistration r)
        {
            return r.Tags.Contains(TagSanSang);
        }

        private static Task VietSong(HttpContext context, HealthReport bao)
        {
            return VietJson(context, "live", bao);
        }

        private static Task VietSanSang(HttpContext context, HealthReport bao)
        {
            string trangThai;
            if (bao.Status == HealthStatus.Healthy)
            {
                trangThai = "ready";
            }
            else if (bao.Status == HealthStatus.Degraded)
            {
                trangThai = "degraded";
            }
            else
            {
                trangThai = "not_ready";
            }

            return VietJson(context, trangThai, bao);
        }

        private static Task VietJson(HttpContext context, string trangThai, HealthReport bao)
        {
            context.Response.ContentType = "application/json; charset=utf-8";
            ArrayBufferWriter<byte> dem = new ArrayBufferWriter<byte>();
            using (Utf8JsonWriter w = new Utf8JsonWriter(dem))
            {
                w.WriteStartObject();
                w.WriteString("status", trangThai);

                // Chi liet ke phep kiem KHONG dat (ngan gon): ten + ma ly do. Khong in exception.
                w.WriteStartArray("problems");
                foreach (KeyValuePair<string, HealthReportEntry> e in bao.Entries)
                {
                    if (e.Value.Status == HealthStatus.Healthy)
                    {
                        continue;
                    }

                    w.WriteStartObject();
                    w.WriteString("check", e.Key);
                    w.WriteString("status", e.Value.Status == HealthStatus.Degraded ? "degraded" : "unhealthy");
                    w.WriteString("reason", e.Value.Description);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            return context.Response.Body.WriteAsync(dem.WrittenMemory, context.RequestAborted).AsTask();
        }

        /// <summary>Phep kiem + bo nho giu ket qua vai giay.</summary>
        private sealed class PhepKiemCoGiu
        {
            private readonly KiemTraSan _kiem;
            private readonly TimeSpan _giu;
            private readonly object _khoa = new object();
            private DateTimeOffset _hetHan = DateTimeOffset.MinValue;
            private string? _lyDo;

            public PhepKiemCoGiu(KiemTraSan kiem, TimeSpan giu)
            {
                _kiem = kiem;
                _giu = giu;
            }

            public async Task<string?> ChayAsync(IServiceProvider dichVu, CancellationToken ct)
            {
                DateTimeOffset bayGio = DateTimeOffset.UtcNow;
                if (_giu > TimeSpan.Zero)
                {
                    lock (_khoa)
                    {
                        if (bayGio < _hetHan)
                        {
                            return _lyDo;
                        }
                    }
                }

                // Scope RIENG cua phep kiem (khong dung scope cua health check service): phep kiem bi bo do het han ma van dang chay
                // (vd dang mo ket noi DB) thi DbContext cua no chi bi huy khi chinh phep kiem ket thuc, khong bi dong ngang xuong.
                string? lyDo;
                using (IServiceScope scope = dichVu.GetRequiredService<IServiceScopeFactory>().CreateScope())
                {
                    lyDo = await _kiem(scope.ServiceProvider, ct).ConfigureAwait(false);
                }

                if (_giu > TimeSpan.Zero)
                {
                    lock (_khoa)
                    {
                        _lyDo = lyDo;
                        _hetHan = DateTimeOffset.UtcNow + _giu;
                    }
                }

                return lyDo;
            }
        }

        private sealed class KiemTraSanCheck : IHealthCheck
        {
            private readonly IServiceProvider _dichVu;
            private readonly PhepKiemCoGiu _phep;
            private readonly HealthStatus _khiLoi;

            public KiemTraSanCheck(IServiceProvider dichVu, PhepKiemCoGiu phep, HealthStatus khiLoi)
            {
                _dichVu = dichVu;
                _phep = phep;
                _khiLoi = khiLoi;
            }

            public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
            {
                try
                {
                    // WaitAsync: phep kiem khong ton trong token (vd goi thu vien khong nhan token) van bi cat dung han.
                    Task<string?> viec = _phep.ChayAsync(_dichVu, cancellationToken);
                    string? lyDo;
                    try
                    {
                        lyDo = await viec.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Bo viec dang chay do, nhung doc loi cua no de khong thanh "unobserved task exception".
                        _ = viec.ContinueWith(
                            t => t.Exception,
                            CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted,
                            TaskScheduler.Default);
                        throw;
                    }

                    if (lyDo == null)
                    {
                        return HealthCheckResult.Healthy();
                    }

                    return new HealthCheckResult(_khiLoi, lyDo);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Qua han (HealthCheckRegistration.Timeout) hoac probe bi huy: coi nhu khong dat.
                    return new HealthCheckResult(_khiLoi, "qua_han_kiem_tra");
                }
                catch (Exception ex)
                {
                    ILogger? logger = _dichVu.GetService<ILoggerFactory>()?.CreateLogger("Crowd.Health");
                    if (logger != null)
                    {
                        logger.LogWarning(ex, "Phep kiem san sang {Ten} loi", context.Registration.Name);
                    }

                    return new HealthCheckResult(_khiLoi, "loi_khi_kiem_tra");
                }
            }
        }
    }
}
