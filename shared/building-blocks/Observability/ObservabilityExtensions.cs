using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using Crowd.BuildingBlocks.Correlation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// MOT dong dang ky quan sat cho moi service .NET (docs/giam-sat-va-k8s.md muc 2.2, 2.3):
    ///
    ///   builder.AddCrowdObservability("identity-svc");     // dau Program.cs
    ///   ...
    ///   app.MapCrowdOps();                                 // cuoi Program.cs: /metrics, /health/live, /health/ready
    ///
    /// So lieu: OpenTelemetry SDK → bo xuat Prometheus o GET /metrics (ASP.NET Core, HttpClient, gRPC, Npgsql, EF Core,
    /// runtime, tien trinh + so lieu nghiep vu "crowd_*").
    /// Trace: ASP.NET Core vao, HttpClient / gRPC ra, Npgsql (cau SQL), Redis, va span gui / nhan tin RabbitMQ / Kafka
    /// (<see cref="TraceContext"/>). Bo xuat OTLP chi bat khi co OTEL_EXPORTER_OTLP_ENDPOINT — khong co thi van tao span
    /// (de log co trace_id, tin mang duoc traceparent) nhung khong gui di dau.
    ///
    /// Bien moi truong chuan OpenTelemetry duoc SDK doc: OTEL_SERVICE_NAME (ten service; mac dinh la ten truyen vao),
    /// OTEL_EXPORTER_OTLP_ENDPOINT, OTEL_TRACES_SAMPLER (+ _ARG).
    /// </summary>
    public static class ObservabilityExtensions
    {
        /// <summary>Dang ky quan sat + log JSON co trace_id cho mot service Web (xem chu thich lop).</summary>
        public static WebApplicationBuilder AddCrowdObservability(this WebApplicationBuilder builder, string tenService)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.Services.AddCrowdObservability(builder.Configuration, tenService);
            builder.Logging.AddCrowdJsonLog(builder.Configuration);
            return builder;
        }

        /// <summary>
        /// Phan dang ky dich vu (tach rieng de test dung host nho ma khong can WebApplicationBuilder day du).
        /// </summary>
        public static IServiceCollection AddCrowdObservability(this IServiceCollection services, IConfiguration cauHinh, string tenService)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (cauHinh == null)
            {
                throw new ArgumentNullException(nameof(cauHinh));
            }

            if (string.IsNullOrWhiteSpace(tenService))
            {
                throw new ArgumentException("ten service khong duoc rong", nameof(tenService));
            }

            // Bien OTEL_SERVICE_NAME thang ten mac dinh: mot anh Docker chay duoc voi ten khac nhau o tung moi truong.
            string? tuMoiTruong = cauHinh["OTEL_SERVICE_NAME"];
            string ten = string.IsNullOrWhiteSpace(tuMoiTruong) ? tenService : tuMoiTruong;
            bool guiOtlp = !string.IsNullOrWhiteSpace(cauHinh["OTEL_EXPORTER_OTLP_ENDPOINT"])
                || !string.IsNullOrWhiteSpace(cauHinh["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"]);

            services.AddHealthChecks();

            services.AddOpenTelemetry()
                .ConfigureResource(r => r.AddService(ten))
                .WithMetrics(m =>
                {
                    m.AddAspNetCoreInstrumentation();
                    m.AddHttpClientInstrumentation();
                    m.AddRuntimeInstrumentation();
                    m.AddProcessInstrumentation();

                    // gRPC (Grpc.AspNetCore / Grpc.Net.Client tu phat so lieu), Npgsql, EF Core, Kestrel va so lieu nghiep vu.
                    m.AddMeter(CrowdTelemetry.TenMeter);
                    m.AddMeter("Grpc.AspNetCore.Server");
                    m.AddMeter("Grpc.Net.Client");
                    m.AddMeter("Npgsql");
                    m.AddMeter("Microsoft.EntityFrameworkCore");
                    m.AddMeter("Microsoft.AspNetCore.Server.Kestrel");
                    m.AddPrometheusExporter();
                })
                .WithTracing(t =>
                {
                    t.AddAspNetCoreInstrumentation(o =>
                    {
                        // kubelet va Prometheus goi /health, /metrics lien tuc — khong dang mot span nao.
                        o.Filter = KhongPhaiDuongVanHanh;
                        o.EnrichWithHttpRequest = GanCorrelationTuRequest;
                        o.EnrichWithHttpResponse = GanCorrelationTuPhanHoi;
                    });
                    t.AddHttpClientInstrumentation(o =>
                    {
                        o.EnrichWithHttpRequestMessage = GanCorrelationTuYeuCauRa;
                    });
                    t.AddGrpcClientInstrumentation();
                    t.AddSource("Npgsql");
                    t.AddSource(CrowdTelemetry.TenNguonTrace);
                    t.AddRedisInstrumentation();
                    if (guiOtlp)
                    {
                        // Gui theo lo o luong nen; Collector chua chay chi lam lo bi bo, khong chan / lam cham request.
                        t.AddOtlpExporter();
                    }
                });

            return services;
        }

        /// <summary>
        /// Log JSON co trace_id / span_id khi cau hinh doi formatter "json" (compose / Helm dat
        /// Logging__Console__FormatterName=json). Cau hinh khac (dev chay tay) giu nguyen formatter dang dung.
        /// </summary>
        public static ILoggingBuilder AddCrowdJsonLog(this ILoggingBuilder logging, IConfiguration cauHinh)
        {
            if (logging == null)
            {
                throw new ArgumentNullException(nameof(logging));
            }

            if (cauHinh == null)
            {
                throw new ArgumentNullException(nameof(cauHinh));
            }

            string? tenFormatter = cauHinh["Logging:Console:FormatterName"];
            if (string.Equals(tenFormatter, "json", StringComparison.OrdinalIgnoreCase))
            {
                logging.AddConsoleFormatter<CrowdJsonLogFormatter, JsonConsoleFormatterOptions>();
                logging.AddConsole(o => o.FormatterName = CrowdJsonLogFormatter.Ten);
            }

            return logging;
        }

        private static bool KhongPhaiDuongVanHanh(HttpContext context)
        {
            return !CrowdHealth.LaDuongVanHanh(context.Request.Path);
        }

        private static void GanCorrelationTuRequest(Activity span, HttpRequest request)
        {
            string? ma = request.Headers[CorrelationHeaders.HeaderName];
            if (!string.IsNullOrEmpty(ma))
            {
                span.SetTag(CrowdTelemetry.TagCorrelationId, ma);
            }
        }

        /// <summary>Gateway sinh correlationId SAU khi span bat dau nen doc lai luc ket thuc (header request hoac phan hoi).</summary>
        private static void GanCorrelationTuPhanHoi(Activity span, HttpResponse response)
        {
            string? ma = response.HttpContext.Request.Headers[CorrelationHeaders.HeaderName];
            if (string.IsNullOrEmpty(ma))
            {
                ma = response.Headers[CorrelationHeaders.HeaderName];
            }

            if (!string.IsNullOrEmpty(ma))
            {
                span.SetTag(CrowdTelemetry.TagCorrelationId, ma.ToString());
            }
        }

        private static void GanCorrelationTuYeuCauRa(Activity span, HttpRequestMessage yeuCau)
        {
            IEnumerable<string>? ma;
            if (yeuCau.Headers.TryGetValues(CorrelationHeaders.HeaderName, out ma))
            {
                foreach (string m in ma)
                {
                    span.SetTag(CrowdTelemetry.TagCorrelationId, m);
                    break;
                }
            }
        }
    }
}
