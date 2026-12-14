using System;
using System.Diagnostics;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// Truyen ngu canh truy vet W3C (header <c>traceparent</c>) qua tin RabbitMQ / Kafka va tao span gui / nhan.
    ///
    /// Vi sao tu viet ma khong dung goi instrumentation RabbitMQ / Kafka: hai thu vien tin nhan cua he thong da tu dung
    /// khung gui / nhan (outbox, EventConsumer, KafkaEventConsumer) nen chi can ba viec nho — doc header, bat dau span, ghi
    /// header — va giu duoc ten thuoc tinh theo semantic conventions cua messaging.
    ///
    /// Outbox gui BAT DONG BO (tien trinh nen, khong con request goc), nen ngu canh duoc chep vao dong outbox luc ghi
    /// (cot trace_parent) va lay lai o day lam cha cua span gui.
    /// </summary>
    public static class TraceContext
    {
        /// <summary>Do dai toi da cua traceparent W3C (2 + 1 + 32 + 1 + 16 + 1 + 2).</summary>
        public const int DoDaiToiDa = 55;

        /// <summary>traceparent cua span dang chay, null neu khong co (khong ai lang nghe, hoac ngoai request).</summary>
        public static string? HienTai()
        {
            return CuaSpan(Activity.Current);
        }

        /// <summary>traceparent cua mot span (null neu span null hoac khong theo dinh dang W3C).</summary>
        public static string? CuaSpan(Activity? span)
        {
            if (span == null || span.IdFormat != ActivityIdFormat.W3C)
            {
                return null;
            }

            string? id = span.Id;
            if (id == null || id.Length != DoDaiToiDa)
            {
                return null;
            }

            return id;
        }

        /// <summary>
        /// Gia tri mot header tin (RabbitMQ tra byte[] cho chuoi, Kafka tra byte[]) thanh chuoi; kieu khac / khong co → null.
        /// </summary>
        public static string? DocGiaTriHeader(object? giaTri)
        {
            byte[]? byteGiaTri = giaTri as byte[];
            if (byteGiaTri != null)
            {
                return System.Text.Encoding.UTF8.GetString(byteGiaTri);
            }

            return giaTri as string;
        }

        /// <summary>
        /// traceparent trong header cua tin RabbitMQ (null neu khong co). Header kieu IDictionary nen dung duoc cho ca
        /// BasicProperties.Headers lan tu dien dung tay trong test.
        /// </summary>
        public static string? DocTraceParent(IDictionary<string, object?>? headers)
        {
            if (headers == null)
            {
                return null;
            }

            object? giaTri;
            if (!headers.TryGetValue(CrowdTelemetry.HeaderTraceParent, out giaTri))
            {
                return null;
            }

            return DocGiaTriHeader(giaTri);
        }

        /// <summary>Doc traceparent hop le; sai dinh dang thi false (coi nhu khong co, khong bao gio lam hong viec xu ly tin).</summary>
        public static bool TryDoc(string? traceParent, out ActivityContext ngu)
        {
            ngu = default;
            if (string.IsNullOrEmpty(traceParent) || traceParent.Length != DoDaiToiDa)
            {
                return false;
            }

            return ActivityContext.TryParse(traceParent, null, true, out ngu);
        }

        /// <summary>
        /// Bat dau span GUI (Producer). Cha = <paramref name="traceParentCha"/> neu co (dong outbox mang ngu canh cua request
        /// goc), khong thi span dang chay. Tra null khi khong ai lang nghe nguon trace (test, chua bat quan sat).
        /// </summary>
        public static Activity? BatDauGui(string tenSpan, string heThong, string dich, string khoa, string? traceParentCha, Guid? correlationId)
        {
            Activity? span = BatDau(tenSpan, ActivityKind.Producer, traceParentCha);
            GanThuocTinh(span, heThong, dich, khoa, "publish", correlationId);
            return span;
        }

        /// <summary>
        /// Bat dau span NHAN (Consumer) voi cha la traceparent lay tu header tin (khong co / sai thi mo trace moi).
        /// </summary>
        public static Activity? BatDauNhan(string tenSpan, string heThong, string dich, string khoa, string? traceParentCuaTin, Guid? correlationId)
        {
            Activity? span = BatDau(tenSpan, ActivityKind.Consumer, traceParentCuaTin);
            GanThuocTinh(span, heThong, dich, khoa, "process", correlationId);
            return span;
        }

        /// <summary>
        /// Gia tri ghi vao header <c>traceparent</c> cua tin: ngu canh cua span gui; khong co span thi chuyen tiep nguyen
        /// ngu canh da luu (van noi duoc trace du noi gui khong bat quan sat).
        /// </summary>
        public static string? GiaTriHeader(Activity? spanGui, string? traceParentDaLuu)
        {
            string? tuSpan = CuaSpan(spanGui);
            if (tuSpan != null)
            {
                return tuSpan;
            }

            return string.IsNullOrEmpty(traceParentDaLuu) ? null : traceParentDaLuu;
        }

        /// <summary>Danh dau span loi (kem ten kieu loi, khong kem noi dung loi vi co the chua du lieu nhay cam).</summary>
        public static void DanhDauLoi(Activity? span, Exception ex)
        {
            if (span == null || ex == null)
            {
                return;
            }

            span.SetStatus(ActivityStatusCode.Error);
            span.SetTag("error.type", ex.GetType().FullName);
        }

        private static Activity? BatDau(string tenSpan, ActivityKind loai, string? traceParentCha)
        {
            ActivityContext cha;
            if (TryDoc(traceParentCha, out cha))
            {
                return CrowdTelemetry.NguonTrace.StartActivity(tenSpan, loai, cha);
            }

            return CrowdTelemetry.NguonTrace.StartActivity(tenSpan, loai);
        }

        private static void GanThuocTinh(Activity? span, string heThong, string dich, string khoa, string thaoTac, Guid? correlationId)
        {
            if (span == null)
            {
                return;
            }

            span.SetTag("messaging.system", heThong);
            span.SetTag("messaging.destination.name", dich);
            span.SetTag("messaging.operation.type", thaoTac);
            if (heThong == "rabbitmq")
            {
                span.SetTag("messaging.rabbitmq.destination.routing_key", khoa);
            }

            if (correlationId.HasValue)
            {
                span.SetTag(CrowdTelemetry.TagCorrelationId, correlationId.Value.ToString("D"));
            }
        }
    }
}
