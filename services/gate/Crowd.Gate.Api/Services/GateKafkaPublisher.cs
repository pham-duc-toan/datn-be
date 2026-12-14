using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
using Crowd.Contracts.Gate;

namespace Crowd.Gate.Api.Services
{
    /// <summary>
    /// Gui gate.solved + click.validated THANG sang Kafka (kien truc 3.75), thay chang outbox Postgres → RabbitMQ:
    ///   - gate.solved     → topic gate.solved,           khoa phan vung = ProjectId;
    ///   - click.validated → topic gate.click-validated,  khoa phan vung = SharerId.
    /// Noi dung = EventEnvelope JSON nhu truoc (payload + version khong doi). EventId TAT DINH theo (click_id, loai) nen
    /// muc stream giao lai → gui lai CUNG event: ben nhan chan trung ngay o processed_events.
    /// </summary>
    public sealed class GateKafkaPublisher
    {
        public const string Producer = "gate-svc";

        private readonly KafkaEventProducer _kafka;

        public GateKafkaPublisher(KafkaEventProducer kafka)
        {
            if (kafka == null)
            {
                throw new ArgumentNullException(nameof(kafka));
            }

            _kafka = kafka;
        }

        /// <summary>Gui ca lo; tra ve khi Kafka da xac nhan MOI ban ghi (acks=all). Nem loi neu khong.</summary>
        public Task GuiAsync(IReadOnlyList<MucSuKien> lo, CancellationToken ct)
        {
            return _kafka.GuiLoAsync(TaoBanGui(lo), ct);
        }

        /// <summary>Kafka con tra loi khong (nem loi = dang sap) — relay dung de phan biet "muc nay loi" voi "Kafka dang sap".</summary>
        public Task KiemTraAsync(CancellationToken ct)
        {
            return Task.Run(() => _kafka.KiemTra(TimeSpan.FromSeconds(5)), ct);
        }

        /// <summary>Muc stream → cac ban gui (ham thuan — test duoc). Luot xem / truot khong co gi de gui.</summary>
        public static List<BanGuiKafka> TaoBanGui(IReadOnlyList<MucSuKien> lo)
        {
            if (lo == null)
            {
                throw new ArgumentNullException(nameof(lo));
            }

            List<BanGuiKafka> ds = new List<BanGuiKafka>();
            foreach (MucSuKien m in lo)
            {
                // CorrelationId = click_id: nhan va tien cua cung mot luot dung chung mot dau vet tra cuu.
                Guid correlation = m.Row.ClickId;
                if (m.Solved != null && m.Solved.Labels.Count > 0)
                {
                    EventEnvelope<GateSolved> e = EventEnvelope.Create(
                        Producer, correlation, m.Solved, causationId: null, actor: null, occurredAt: m.Solved.SolvedAt);
                    e = e with { EventId = GateKafka.EventIdTatDinh(m.Row.ClickId, GateSolved.EventType) };
                    ds.Add(TaoBan(GateKafka.TopicGateSolved, GateKafka.KhoaPhanVung(m.Solved), e, m.TraceParent));
                }

                if (m.Click != null)
                {
                    EventEnvelope<ClickValidated> e = EventEnvelope.Create(
                        Producer, correlation, m.Click, causationId: null, actor: null, occurredAt: m.Click.ValidatedAt);
                    e = e with { EventId = GateKafka.EventIdTatDinh(m.Row.ClickId, ClickValidated.EventType) };
                    ds.Add(TaoBan(GateKafka.TopicClickValidated, GateKafka.KhoaPhanVung(m.Click), e, m.TraceParent));
                }
            }

            return ds;
        }

        private static BanGuiKafka TaoBan<TPayload>(string topic, string khoa, EventEnvelope<TPayload> e, string? traceParent)
            where TPayload : class, IEventPayload
        {
            Dictionary<string, string> header = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(traceParent))
            {
                // Producer Kafka lay day lam cha cua span gui roi ghi traceparent cua span gui vao header.
                header[CrowdTelemetry.HeaderTraceParent] = traceParent;
            }

            header["event-type"] = e.EventType;
            header["event-id"] = e.EventId.ToString("D");
            header["correlation-id"] = e.CorrelationId.ToString("D");
            return new BanGuiKafka
            {
                Topic = topic,
                Khoa = khoa,
                NoiDung = JsonSerializer.SerializeToUtf8Bytes(e, CrowdJson.Options),
                Header = header,
            };
        }
    }
}
