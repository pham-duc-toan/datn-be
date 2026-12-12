using System;
using System.Collections.Generic;
using System.Text;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Contracts.Gate;
using Crowd.Gate.Api.Services;
using Crowd.Gate.Infrastructure.ClickHouse;
using Crowd.Labeling;

namespace Crowd.Gate.Tests
{
    /// <summary>
    /// gate gui gate.solved + click.validated thang sang Kafka (kien truc 3.75): dung topic, dung khoa phan vung, EventId tat
    /// dinh de muc stream giao lai khong tao event "moi" ben nhan khong nhan ra.
    /// </summary>
    public sealed class GateKafkaPublisherTests
    {
        private static readonly LabelSchema PhanLoaiAnh = LabelSchema.Doc(
            "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"cho\",\"meo\"]}]}");

        private static readonly Guid DuAn = Guid.NewGuid();
        private static readonly Guid ChuLink = Guid.NewGuid();

        private static MucSuKien MucTinhTien()
        {
            Guid mau = Guid.NewGuid();
            DateTimeOffset luc = new DateTimeOffset(2026, 12, 12, 3, 0, 0, TimeSpan.Zero);
            MucSuKien nhap = new MucSuKien
            {
                Row = new DongClick
                {
                    ClickId = Guid.NewGuid(),
                    At = luc,
                    Kind = "submit",
                    Outcome = string.Empty,
                    LinkId = Guid.NewGuid(),
                    OwnerId = ChuLink,
                    ProjectId = DuAn,
                },
                Solved = new GateSolved
                {
                    SessionId = Guid.NewGuid(),
                    LinkId = Guid.NewGuid(),
                    ProjectId = DuAn,
                    Labels = new List<GateLabel>
                    {
                        new GateLabel
                        {
                            SampleId = mau,
                            SampleMetadata = RawJson.Tu("{}"),
                            LabelPayload = LabelPayload.Tao(PhanLoaiAnh, "{\"loai\":{\"labelIds\":[\"cho\"]}}", null),
                        },
                    },
                    SolvedAt = luc,
                },
                DonGiaVnd = 50,
                PhiMoiNhanVnd = 10,
            };
            return SuKienCong.HoanTat(nhap, "tinhTien", mau.ToString("D"));
        }

        [Fact]
        public void Luot_tinh_tien_gui_hai_ban_dung_topic_va_khoa_phan_vung()
        {
            MucSuKien m = MucTinhTien();

            List<BanGuiKafka> ds = GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { m });

            Assert.Equal(2, ds.Count);
            BanGuiKafka solved = ds.Find(b => b.Topic == GateKafka.TopicGateSolved)!;
            BanGuiKafka click = ds.Find(b => b.Topic == GateKafka.TopicClickValidated)!;
            Assert.Equal(DuAn.ToString("D"), solved.Khoa);
            Assert.Equal(ChuLink.ToString("D"), click.Khoa);
            Assert.Equal(GateSolved.EventType, solved.Header!["event-type"]);
            Assert.Equal(ClickValidated.EventType, click.Header!["event-type"]);
        }

        [Fact]
        public void Noi_dung_la_envelope_doc_lai_duoc_va_giu_nguyen_payload()
        {
            MucSuKien m = MucTinhTien();

            List<BanGuiKafka> ds = GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { m });
            BanGuiKafka click = ds.Find(b => b.Topic == GateKafka.TopicClickValidated)!;
            BanGuiKafka solved = ds.Find(b => b.Topic == GateKafka.TopicGateSolved)!;

            EventEnvelope<ClickValidated> ec = EventEnvelope.Deserialize<ClickValidated>(click.NoiDung);
            EventEnvelope<GateSolved> es = EventEnvelope.Deserialize<GateSolved>(solved.NoiDung);
            Assert.Equal(m.Click, ec.Payload);
            Assert.Equal(m.Solved!.SessionId, es.Payload.SessionId);
            Assert.Equal(1, ec.Version);
            Assert.Equal(GateKafkaPublisher.Producer, ec.Producer);
            // Hai su kien cua cung mot luot dung chung correlationId = click_id.
            Assert.Equal(m.Row.ClickId, ec.CorrelationId);
            Assert.Equal(m.Row.ClickId, es.CorrelationId);
        }

        [Fact]
        public void Gui_lai_cung_muc_cho_cung_event_id_con_hai_loai_khac_nhau()
        {
            MucSuKien m = MucTinhTien();

            EventEnvelope<ClickValidated> lan1 = EventEnvelope.Deserialize<ClickValidated>(
                GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { m }).Find(b => b.Topic == GateKafka.TopicClickValidated)!.NoiDung);
            EventEnvelope<ClickValidated> lan2 = EventEnvelope.Deserialize<ClickValidated>(
                GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { m }).Find(b => b.Topic == GateKafka.TopicClickValidated)!.NoiDung);
            EventEnvelope<GateSolved> nhan = EventEnvelope.Deserialize<GateSolved>(
                GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { m }).Find(b => b.Topic == GateKafka.TopicGateSolved)!.NoiDung);

            Assert.Equal(lan1.EventId, lan2.EventId);
            Assert.NotEqual(lan1.EventId, nhan.EventId);
            Assert.Equal(GateKafka.EventIdTatDinh(m.Row.ClickId, ClickValidated.EventType), lan1.EventId);
        }

        [Fact]
        public void Luot_khong_tinh_tien_chi_gui_nhan_va_luot_xem_khong_gui_gi()
        {
            MucSuKien khongTien = MucTinhTien();
            khongTien.Click = null;
            MucSuKien luotXem = new MucSuKien
            {
                Row = new DongClick { ClickId = Guid.NewGuid(), At = DateTimeOffset.UtcNow, Kind = "view", OwnerId = ChuLink },
            };

            List<BanGuiKafka> ds = GateKafkaPublisher.TaoBanGui(new List<MucSuKien> { khongTien, luotXem });

            Assert.Single(ds);
            Assert.Equal(GateKafka.TopicGateSolved, ds[0].Topic);
            Assert.Contains("\"sessionId\"", Encoding.UTF8.GetString(ds[0].NoiDung), StringComparison.Ordinal);
        }
    }
}
