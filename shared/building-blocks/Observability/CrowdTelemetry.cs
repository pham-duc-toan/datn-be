using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// Ten nguon trace / so lieu dung chung (docs/giam-sat-va-k8s.md, muc 2.2 va 2.3).
    ///
    /// MOT ActivitySource cho moi span tin nhan (gui / nhan RabbitMQ, Kafka) va MOT Meter cho moi so lieu nghiep vu
    /// "crowd_*". So lieu HTTP / gRPC / runtime do cac goi instrumentation tu phat, khong khai o day.
    ///
    /// Ten instrument dung dang cham kieu OpenTelemetry; bo xuat Prometheus doi thanh ten co gach duoi va tu them hau to
    /// (counter → _total, don vi "s" → _seconds): "crowd.event.consumed" ra "crowd_event_consumed_total".
    /// </summary>
    public static class CrowdTelemetry
    {
        /// <summary>Ten ActivitySource cua span tin nhan.</summary>
        public const string TenNguonTrace = "Crowd.Messaging";

        /// <summary>Ten Meter cua so lieu nghiep vu.</summary>
        public const string TenMeter = "Crowd";

        /// <summary>Ten header W3C mang ngu canh truy vet trong tin RabbitMQ / Kafka.</summary>
        public const string HeaderTraceParent = "traceparent";

        /// <summary>Thuoc tinh span mang correlationId hien co (giu nguyen, chi gan them).</summary>
        public const string TagCorrelationId = "crowd.correlation_id";

        public const string KetQuaOk = "ok";

        public const string KetQuaRetry = "retry";

        public const string KetQuaDead = "dead";

        public static readonly ActivitySource NguonTrace = new ActivitySource(TenNguonTrace);

        public static readonly Meter Meter = new Meter(TenMeter);

        private static readonly Counter<long> EventDaNhan = Meter.CreateCounter<long>(
            "crowd.event.consumed",
            unit: "{event}",
            description: "So tin su kien da nhan, theo loai su kien va ket cuc (ok | retry | dead).");

        /// <summary>
        /// Ghi MOT lan nhan tin. <paramref name="eventType"/> la loai su kien (tap huu han, vd project.graded) — KHONG
        /// bao gio truyen id; <paramref name="ketQua"/> la KetQuaOk / KetQuaRetry / KetQuaDead.
        /// </summary>
        public static void GhiEventDaNhan(string eventType, string ketQua)
        {
            EventDaNhan.Add(
                1,
                new KeyValuePair<string, object?>("event", eventType),
                new KeyValuePair<string, object?>("result", ketQua));
        }
    }
}
