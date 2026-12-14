using System.Diagnostics;
using System.Text.Json;
using Crowd.BuildingBlocks.Observability;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>Log JSON mot dong: cung ten truong voi formatter "json" cu + trace_id / span_id khi dang trong span.</summary>
    [Collection("QuanSat")]
    public sealed class CrowdJsonLogFormatterTests
    {
        private static CrowdJsonLogFormatter TaoFormatter()
        {
            ServiceCollection s = new ServiceCollection();
            s.Configure<JsonConsoleFormatterOptions>(o =>
            {
                o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
                o.UseUtcTimestamp = true;
            });
            ServiceProvider sp = s.BuildServiceProvider();
            return new CrowdJsonLogFormatter(sp.GetRequiredService<IOptionsMonitor<JsonConsoleFormatterOptions>>());
        }

        private static JsonElement Ghi(CrowdJsonLogFormatter f, LogLevel muc, string thongDiep, Exception? loi)
        {
            LogEntry<string> entry = new LogEntry<string>(muc, "Crowd.Thu", new EventId(0), thongDiep, loi, (st, ex) => st);
            using (StringWriter w = new StringWriter())
            {
                f.Write(entry, null, w);
                string[] dong = w.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
                Assert.Single(dong);
                return JsonDocument.Parse(dong[0]).RootElement.Clone();
            }
        }

        [Fact]
        public void Ngoai_span_khong_co_trace_id_va_giu_cac_truong_cu()
        {
            Activity.Current = null;

            JsonElement j = Ghi(TaoFormatter(), LogLevel.Warning, "xin chao", null);

            Assert.Equal("Warning", j.GetProperty("LogLevel").GetString());
            Assert.Equal("Crowd.Thu", j.GetProperty("Category").GetString());
            Assert.Equal("xin chao", j.GetProperty("Message").GetString());
            Assert.True(j.TryGetProperty("Timestamp", out _));
            Assert.False(j.TryGetProperty("trace_id", out _));
            Assert.False(j.TryGetProperty("span_id", out _));
            Assert.False(j.TryGetProperty("Exception", out _));
        }

        [Fact]
        public void Trong_span_co_trace_id_va_span_id_dang_hex_va_exception()
        {
            using ActivitySource nguon = new ActivitySource("Crowd.Tests.Log");
            using ActivityListener listener = new ActivityListener
            {
                ShouldListenTo = n => n.Name == "Crowd.Tests.Log",
                Sample = (ref ActivityCreationOptions<ActivityContext> o) => ActivitySamplingResult.AllDataAndRecorded,
            };
            ActivitySource.AddActivityListener(listener);

            using (Activity? span = nguon.StartActivity("viec"))
            {
                Assert.NotNull(span);
                JsonElement j = Ghi(TaoFormatter(), LogLevel.Error, "hong", new InvalidOperationException("loi that"));

                Assert.Equal(span!.TraceId.ToHexString(), j.GetProperty("trace_id").GetString());
                Assert.Equal(span.SpanId.ToHexString(), j.GetProperty("span_id").GetString());
                Assert.Contains("loi that", j.GetProperty("Exception").GetString());
                Assert.Equal("Error", j.GetProperty("LogLevel").GetString());
            }
        }
    }
}
