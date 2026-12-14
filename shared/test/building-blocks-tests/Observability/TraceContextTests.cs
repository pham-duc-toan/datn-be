using System.Diagnostics;
using Crowd.BuildingBlocks.Observability;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>
    /// Ngu canh truy vet W3C di xuyen tin nhan: span gui noi tiep trace cua request, header traceparent mang span gui, span nhan
    /// noi tiep span gui — CUNG trace id tu dau toi cuoi (docs/giam-sat-va-k8s.md muc 2.3).
    /// </summary>
    // Cung mot collection: OpenTelemetry trong host test lang nghe nguon trace toan cuc, test span khong duoc chay song song voi no.
    [Collection("QuanSat")]
    public sealed class TraceContextTests : IDisposable
    {
        private readonly ActivitySource _nguonRequest = new ActivitySource("Crowd.Tests.Request");
        private readonly ActivityListener _listener;

        public TraceContextTests()
        {
            // Nghe ca nguon request gia lap lan nguon tin nhan that — nhu OpenTelemetry SDK trong service.
            _listener = new ActivityListener
            {
                ShouldListenTo = nguon => nguon.Name == "Crowd.Tests.Request" || nguon.Name == CrowdTelemetry.TenNguonTrace,
                Sample = (ref ActivityCreationOptions<ActivityContext> o) => ActivitySamplingResult.AllDataAndRecorded,
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public void Dispose()
        {
            _listener.Dispose();
            _nguonRequest.Dispose();
        }

        [Fact]
        public void HienTai_la_null_khi_khong_co_span()
        {
            Activity.Current = null;

            Assert.Null(TraceContext.HienTai());
        }

        [Fact]
        public void HienTai_tra_traceparent_dang_W3C_cua_span_dang_chay()
        {
            using Activity? goc = _nguonRequest.StartActivity("request");

            string? tp = TraceContext.HienTai();

            Assert.NotNull(goc);
            Assert.Equal(goc!.Id, tp);
            Assert.Equal(55, tp!.Length);
            Assert.StartsWith("00-" + goc.TraceId.ToHexString() + "-" + goc.SpanId.ToHexString() + "-", tp);
        }

        [Fact]
        public void Gui_roi_nhan_cung_trace_id_va_nhan_noi_tiep_span_gui()
        {
            Guid correlationId = Guid.CreateVersion7();

            // 1. Request ghi event vao outbox: traceparent cua request duoc luu lai.
            string traceParentLuu;
            ActivityTraceId traceId;
            using (Activity? request = _nguonRequest.StartActivity("POST /attempts"))
            {
                Assert.NotNull(request);
                traceParentLuu = TraceContext.HienTai()!;
                traceId = request!.TraceId;
            }

            // 2. Dispatcher gui sau do, KHONG con request (Activity.Current = null): span gui noi tiep traceparent da luu.
            Assert.Null(Activity.Current);
            string headerTrenDay;
            ActivitySpanId spanGui;
            using (Activity? gui = TraceContext.BatDauGui("datn.events publish", "rabbitmq", "datn.events", "attempt.submitted", traceParentLuu, correlationId))
            {
                Assert.NotNull(gui);
                Assert.Equal(ActivityKind.Producer, gui!.Kind);
                Assert.Equal(traceId, gui.TraceId);
                Assert.Equal("attempt.submitted", gui.GetTagItem("messaging.rabbitmq.destination.routing_key"));
                Assert.Equal(correlationId.ToString("D"), gui.GetTagItem(CrowdTelemetry.TagCorrelationId));
                headerTrenDay = TraceContext.GiaTriHeader(gui, traceParentLuu)!;
                spanGui = gui.SpanId;
            }

            // 3. Tren day RabbitMQ tra header dang byte[]; consumer doc lai va mo span nhan.
            Dictionary<string, object?> headers = new Dictionary<string, object?>
            {
                { CrowdTelemetry.HeaderTraceParent, System.Text.Encoding.UTF8.GetBytes(headerTrenDay) },
            };
            string? doc = TraceContext.DocTraceParent(headers);
            using (Activity? nhan = TraceContext.BatDauNhan("quality-svc.attempt-submitted process", "rabbitmq", "quality-svc.attempt-submitted", "attempt.submitted", doc, correlationId))
            {
                Assert.NotNull(nhan);
                Assert.Equal(ActivityKind.Consumer, nhan!.Kind);
                Assert.Equal(traceId, nhan.TraceId);
                Assert.Equal(spanGui, nhan.ParentSpanId);
                Assert.Equal(correlationId.ToString("D"), nhan.GetTagItem(CrowdTelemetry.TagCorrelationId));
            }
        }

        [Fact]
        public void Khong_ai_lang_nghe_thi_span_la_null_va_header_chuyen_tiep_traceparent_da_luu()
        {
            // Thu vien khong duoc vo ich: tat het listener → khong span, nhung van giu duoc trace goc de noi tiep.
            _listener.Dispose();
            string luu = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

            Activity? gui = TraceContext.BatDauGui("x publish", "rabbitmq", "x", "k", luu, null);

            Assert.Null(gui);
            Assert.Equal(luu, TraceContext.GiaTriHeader(gui, luu));
        }

        [Fact]
        public void Header_khong_co_hoac_sai_dinh_dang_thi_mo_trace_moi_khong_nem_loi()
        {
            Activity.Current = null;

            using (Activity? a = TraceContext.BatDauNhan("q process", "rabbitmq", "q", "k", null, null))
            {
                Assert.NotNull(a);
                Assert.Equal(default(ActivitySpanId), a!.ParentSpanId);
            }

            using (Activity? b = TraceContext.BatDauNhan("q process", "rabbitmq", "q", "k", "khong-phai-traceparent", null))
            {
                Assert.NotNull(b);
                Assert.Equal(default(ActivitySpanId), b!.ParentSpanId);
            }

            Assert.Null(TraceContext.DocTraceParent(null));
            Assert.Null(TraceContext.DocTraceParent(new Dictionary<string, object?>()));
        }

        [Fact]
        public void DocGiaTriHeader_hieu_byte_va_chuoi()
        {
            Assert.Equal("abc", TraceContext.DocGiaTriHeader(System.Text.Encoding.UTF8.GetBytes("abc")));
            Assert.Equal("abc", TraceContext.DocGiaTriHeader("abc"));
            Assert.Null(TraceContext.DocGiaTriHeader(42));
            Assert.Null(TraceContext.DocGiaTriHeader(null));
        }
    }
}
