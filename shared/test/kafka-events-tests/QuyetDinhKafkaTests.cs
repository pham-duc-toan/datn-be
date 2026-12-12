using System;
using System.Collections.Generic;
using Confluent.Kafka;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.Contracts.Gate;

namespace Crowd.BuildingBlocks.KafkaEvents.Tests
{
    /// <summary>Quyet dinh thuan cua consumer Kafka (kien truc 3.75): offset can commit, ten .dlt, header, khoa chong trung.</summary>
    public sealed class QuyetDinhKafkaTests
    {
        private static TopicPartitionOffset Tpo(string topic, int pv, long offset)
        {
            return new TopicPartitionOffset(new TopicPartition(topic, new Partition(pv)), new Offset(offset));
        }

        [Fact]
        public void Offset_can_commit_la_offset_cuoi_cong_mot_moi_phan_vung()
        {
            List<TopicPartitionOffset> ds = QuyetDinhKafka.OffsetCanCommit(new List<TopicPartitionOffset>
            {
                Tpo("t", 0, 10), Tpo("t", 1, 4), Tpo("t", 0, 12), Tpo("t", 0, 11), Tpo("t", 1, 5),
            });

            Assert.Equal(2, ds.Count);
            Assert.Equal(13L, ds.Find(o => o.Partition.Value == 0)!.Offset.Value);
            Assert.Equal(6L, ds.Find(o => o.Partition.Value == 1)!.Offset.Value);
        }

        [Fact]
        public void Offset_can_commit_khong_gop_hai_topic_khac_nhau()
        {
            List<TopicPartitionOffset> ds = QuyetDinhKafka.OffsetCanCommit(new List<TopicPartitionOffset> { Tpo("a", 0, 1), Tpo("b", 0, 9) });

            Assert.Equal(2, ds.Count);
            Assert.Equal(2L, ds.Find(o => o.Topic == "a")!.Offset.Value);
            Assert.Equal(10L, ds.Find(o => o.Topic == "b")!.Offset.Value);
        }

        [Fact]
        public void Lo_rong_khong_commit_gi()
        {
            Assert.Empty(QuyetDinhKafka.OffsetCanCommit(new List<TopicPartitionOffset>()));
        }

        [Fact]
        public void Ten_dlt_la_topic_cong_duoi_dlt()
        {
            Assert.Equal("gate.solved.dlt", QuyetDinhKafka.TenDlt("gate.solved"));
            Assert.Equal("gate.click-validated.dlt", QuyetDinhKafka.TenDlt("gate.click-validated"));
            Assert.Throws<ArgumentException>(() => QuyetDinhKafka.TenDlt(" "));
        }

        [Fact]
        public void Id_ban_ghi_tat_dinh_theo_vi_tri_va_khac_nhau_khi_khac_vi_tri()
        {
            Guid a = QuyetDinhKafka.IdBanGhi("gate.solved", 2, 100);

            Assert.Equal(a, QuyetDinhKafka.IdBanGhi("gate.solved", 2, 100));
            Assert.NotEqual(a, QuyetDinhKafka.IdBanGhi("gate.solved", 2, 101));
            Assert.NotEqual(a, QuyetDinhKafka.IdBanGhi("gate.solved", 3, 100));
            Assert.NotEqual(a, QuyetDinhKafka.IdBanGhi("gate.click-validated", 2, 100));
        }

        [Fact]
        public void Header_dlt_mang_noi_goc_ly_do_va_cat_ly_do_qua_dai()
        {
            DateTimeOffset luc = new DateTimeOffset(2026, 12, 12, 1, 2, 3, TimeSpan.Zero);

            Dictionary<string, string> h = QuyetDinhKafka.HeaderDlt(
                "gate.solved", 4, 77, "project-svc.gate-solved", QuyetDinhKafka.LoaiLoiMai, new string('x', 5000), luc);

            Assert.Equal("gate.solved", h["dlt-topic-goc"]);
            Assert.Equal("4", h["dlt-phan-vung"]);
            Assert.Equal("77", h["dlt-offset"]);
            Assert.Equal("project-svc.gate-solved", h["dlt-handler"]);
            Assert.Equal("loi_mai", h["dlt-loai"]);
            Assert.Equal(1000, h["dlt-ly-do"].Length);
            Assert.StartsWith("2026-12-12T01:02:03", h["dlt-luc"], StringComparison.Ordinal);
        }

        [Fact]
        public void Producer_idempotent_acks_all_va_het_han_huu_han()
        {
            ProducerConfig cfg = KafkaEventProducer.TaoCauHinh(new KafkaEventOptions { Bootstrap = "kafka:9092", GuiToiDaMs = 15000 });

            Assert.Equal(true, cfg.EnableIdempotence);
            Assert.Equal(Acks.All, cfg.Acks);
            Assert.Equal(15000, cfg.MessageTimeoutMs);
            Assert.Equal("kafka:9092", cfg.BootstrapServers);
        }

        [Fact]
        public void Producer_thieu_bootstrap_thi_bao_loi_ro()
        {
            InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => KafkaEventProducer.TaoCauHinh(new KafkaEventOptions()));

            Assert.Contains("KafkaEvents:Bootstrap", ex.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Message_mang_khoa_noi_dung_va_header()
        {
            Message<string, byte[]> m = KafkaEventProducer.TaoMessage(new BanGuiKafka
            {
                Topic = "gate.solved",
                Khoa = "du-an-1",
                NoiDung = new byte[] { 1, 2, 3 },
                Header = new Dictionary<string, string> { { "event-type", "gate.solved" } },
            });

            Assert.Equal("du-an-1", m.Key);
            Assert.Equal(new byte[] { 1, 2, 3 }, m.Value);
            Assert.Equal(1, m.Headers.Count);
            Assert.Equal("event-type", m.Headers[0].Key);
        }

        [Fact]
        public void Khoa_phan_vung_click_theo_nguoi_chia_se_va_nhan_theo_du_an()
        {
            Guid sharer = Guid.NewGuid();
            Guid duAn = Guid.NewGuid();
            ClickValidated click = new ClickValidated
            {
                ClickId = Guid.NewGuid(),
                LinkId = Guid.NewGuid(),
                SharerId = sharer,
                ProjectId = duAn,
                LabelCount = 1,
                SharerAmountVnd = 10,
                PlatformAmountVnd = 2,
                ValidatedAt = DateTimeOffset.UtcNow,
            };

            Assert.Equal(sharer.ToString("D"), GateKafka.KhoaPhanVung(click));
            Assert.NotEqual(duAn.ToString("D"), GateKafka.KhoaPhanVung(click));
        }

        [Fact]
        public void Event_id_tat_dinh_giong_nhau_khi_cung_luot_cung_loai()
        {
            Guid luot = Guid.NewGuid();

            Guid a = GateKafka.EventIdTatDinh(luot, "click.validated");

            Assert.Equal(a, GateKafka.EventIdTatDinh(luot, "click.validated"));
            Assert.NotEqual(a, GateKafka.EventIdTatDinh(luot, "gate.solved"));
            Assert.NotEqual(a, GateKafka.EventIdTatDinh(Guid.NewGuid(), "click.validated"));
        }
    }
}
