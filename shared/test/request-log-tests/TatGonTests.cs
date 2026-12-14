using System;
using Confluent.Kafka;
using Crowd.BuildingBlocks.RequestLog;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.RequestLog.Tests
{
    /// <summary>
    /// Tat gon (rolling update gui SIGTERM): DI dang ky GhiRequestKafka duoi hai kieu nen Dispose bi goi hai lan; lan hai
    /// khong duoc nem ObjectDisposedException ("handle is destroyed") vi se lam chet tien trinh bang crash.
    /// </summary>
    public sealed class GhiRequestKafkaTatGonTests
    {
        private static IProducer<string, byte[]> TaoProducer()
        {
            // Khong ket noi duoc cung khong sao: Build khong cho broker, bo dem rong thi Flush tra ngay.
            ProducerConfig cfg = new ProducerConfig { BootstrapServers = "127.0.0.1:1", MessageTimeoutMs = 1000 };
            return new ProducerBuilder<string, byte[]>(cfg).Build();
        }

        private static GhiRequestKafka Tao(IProducer<string, byte[]> producer)
        {
            return new GhiRequestKafka(producer, "request-log", 67108864, NullLogger<GhiRequestKafka>.Instance);
        }

        [Fact]
        public void Dispose_hai_lan_khong_nem()
        {
            GhiRequestKafka g = Tao(TaoProducer());
            g.Dispose();
            Exception? loi = Record.Exception(() => g.Dispose());
            Assert.Null(loi);
        }

        [Fact]
        public void Dispose_khi_producer_da_dong_san_khong_nem()
        {
            IProducer<string, byte[]> p = TaoProducer();
            p.Dispose();
            GhiRequestKafka g = Tao(p);
            Exception? loi = Record.Exception(() => g.Dispose());
            Assert.Null(loi);
        }

        [Fact]
        public void Ghi_sau_khi_da_dong_khong_nem()
        {
            GhiRequestKafka g = Tao(TaoProducer());
            g.Dispose();
            BanGhiRequest b = new BanGhiRequest();
            b.Id = "x1";
            Exception? loi = Record.Exception(() => g.Ghi(b));
            Assert.Null(loi);
        }

        [Fact]
        public void Constructor_that_roi_Dispose_hai_lan_khong_nem()
        {
            RequestLogOptions o = new RequestLogOptions { KafkaBootstrap = "127.0.0.1:1" };
            GhiRequestKafka g = new GhiRequestKafka(Options.Create(o), NullLogger<GhiRequestKafka>.Instance);
            g.Dispose();
            Assert.Null(Record.Exception(() => g.Dispose()));
        }
    }
}
