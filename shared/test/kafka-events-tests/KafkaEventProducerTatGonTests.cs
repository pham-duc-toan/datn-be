using System;
using Confluent.Kafka;
using Crowd.BuildingBlocks.KafkaEvents;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.KafkaEvents.Tests
{
    /// <summary>Tat gon: Dispose idempotent, khong nem ObjectDisposedException luc rolling update (SIGTERM).</summary>
    public sealed class KafkaEventProducerTatGonTests
    {
        private static KafkaEventProducer Tao()
        {
            KafkaEventOptions o = new KafkaEventOptions { Bootstrap = "127.0.0.1:1", GuiToiDaMs = 1000 };
            return new KafkaEventProducer(Options.Create(o), NullLogger<KafkaEventProducer>.Instance);
        }

        [Fact]
        public void Dispose_khi_chua_tao_producer_hai_lan_khong_nem()
        {
            KafkaEventProducer k = Tao();
            k.Dispose();
            Assert.Null(Record.Exception(() => k.Dispose()));
        }

        [Fact]
        public void Dispose_hai_lan_sau_khi_producer_da_duoc_tao_khong_nem()
        {
            KafkaEventProducer k = Tao();
            // Hoi metadata voi han 1 ms: that bai (khong co broker) nhung producer da duoc tao.
            Assert.ThrowsAny<KafkaException>(() => k.KiemTra(TimeSpan.FromMilliseconds(1)));
            k.Dispose();
            Assert.Null(Record.Exception(() => k.Dispose()));
        }

        [Fact]
        public void Sau_Dispose_dung_producer_nem_ObjectDisposedException_ro_rang()
        {
            KafkaEventProducer k = Tao();
            k.Dispose();
            Assert.Throws<ObjectDisposedException>(() => k.KiemTra(TimeSpan.FromMilliseconds(1)));
        }
    }
}
