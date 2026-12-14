using System;
using System.Collections.Generic;
using System.Text;
using Confluent.Kafka;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Observability;

namespace Crowd.BuildingBlocks.KafkaEvents.Tests
{
    /// <summary>Header traceparent cua ban ghi Kafka (giam sat 1a): producer ghi cua span gui, thay gia tri ban gui mang san.</summary>
    public sealed class TraceParentKafkaTests
    {
        private const string TpCu = "00-11111111111111111111111111111111-2222222222222222-01";
        private const string TpMoi = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        private static BanGuiKafka Ban(IReadOnlyDictionary<string, string>? header)
        {
            return new BanGuiKafka { Topic = "gate.solved", Khoa = "p1", NoiDung = new byte[] { 1 }, Header = header };
        }

        private static string? Doc(Message<string, byte[]> m)
        {
            byte[]? b;
            if (m.Headers == null || !m.Headers.TryGetLastBytes(CrowdTelemetry.HeaderTraceParent, out b))
            {
                return null;
            }

            return Encoding.UTF8.GetString(b);
        }

        [Fact]
        public void TraceParent_moi_thay_gia_tri_ban_gui_mang_san_va_giu_header_khac()
        {
            BanGuiKafka ban = Ban(new Dictionary<string, string>
            {
                { "event-type", "gate.solved" },
                { CrowdTelemetry.HeaderTraceParent, TpCu },
            });

            Message<string, byte[]> m = KafkaEventProducer.TaoMessage(ban, TpMoi);

            Assert.Equal(TpMoi, Doc(m));
            Assert.Equal(1, m.Headers.Count(h => h.Key == CrowdTelemetry.HeaderTraceParent));
            byte[]? ev;
            Assert.True(m.Headers.TryGetLastBytes("event-type", out ev));
            Assert.Equal("gate.solved", Encoding.UTF8.GetString(ev));
        }

        [Fact]
        public void Khong_co_traceparent_thi_khong_them_header_va_ban_cu_van_chay()
        {
            Assert.Null(KafkaEventProducer.TaoMessage(Ban(null)).Headers);
            Assert.Null(Doc(KafkaEventProducer.TaoMessage(Ban(new Dictionary<string, string> { { "event-type", "x" } }), null)));
        }

        [Fact]
        public void Ban_mang_san_traceparent_ma_khong_co_span_thi_van_chuyen_tiep()
        {
            BanGuiKafka ban = Ban(new Dictionary<string, string> { { CrowdTelemetry.HeaderTraceParent, TpCu } });

            // Khong co span gui: GiaTriHeader tra lai traceparent da luu; ham khong co tham so thu hai cung giu nguyen header.
            Assert.Equal(TpCu, Doc(KafkaEventProducer.TaoMessage(ban, TraceContext.GiaTriHeader(null, TpCu))));
            Assert.Equal(TpCu, Doc(KafkaEventProducer.TaoMessage(ban)));
        }
    }
}
