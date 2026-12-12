using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    /// <summary>Mot ban ghi can gui: topic, khoa phan vung, noi dung (envelope JSON UTF-8) va header tra cuu.</summary>
    public sealed class BanGuiKafka
    {
        public required string Topic { get; init; }

        public required string Khoa { get; init; }

        public required byte[] NoiDung { get; init; }

        public IReadOnlyDictionary<string, string>? Header { get; init; }
    }

    /// <summary>
    /// Producer cho event cong link (kien truc 3.75): idempotent (enable.idempotence=true) va acks=all — gui lai trong
    /// cung phien khong nhan doi o broker. KHONG gui "bo qua": <see cref="GuiLoAsync"/> chi tra ve khi MOI ban ghi da duoc
    /// broker xac nhan; loi (het han, broker sap) thi nem — relay gate giu muc trong Redis Stream, khong XACK.
    ///
    /// Giao lai o tang ung dung (vd gui xong lo nhung tien trinh chet truoc khi XACK) co the sinh ban trung o Kafka;
    /// ben nhan chan nho EventId tat dinh + dau vet processed_events (GateKafka.EventIdTatDinh).
    /// </summary>
    public sealed class KafkaEventProducer : IDisposable
    {
        private readonly KafkaEventOptions _options;
        private readonly ILogger<KafkaEventProducer> _logger;
        private readonly object _khoa = new object();
        private IProducer<string, byte[]>? _producer;
        private volatile bool _hong;

        public KafkaEventProducer(IOptions<KafkaEventOptions> options, ILogger<KafkaEventProducer> logger)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _options = options.Value;
            _logger = logger;
        }

        /// <summary>Cau hinh producer (ham thuan — test duoc): idempotent + acks=all, het han huu han.</summary>
        public static ProducerConfig TaoCauHinh(KafkaEventOptions o)
        {
            if (o == null)
            {
                throw new ArgumentNullException(nameof(o));
            }

            if (string.IsNullOrWhiteSpace(o.Bootstrap))
            {
                throw new InvalidOperationException("Thieu KafkaEvents:Bootstrap.");
            }

            return new ProducerConfig
            {
                BootstrapServers = o.Bootstrap,
                Acks = Acks.All,
                EnableIdempotence = true,
                MessageTimeoutMs = o.GuiToiDaMs,
                LingerMs = 5,
                CompressionType = CompressionType.Lz4,
                ClientId = "crowd-events",
            };
        }

        /// <summary>Gui ca lo; tra ve khi tat ca da duoc broker xac nhan. Nem loi neu BAT KY ban ghi nao khong gui duoc.</summary>
        public async Task GuiLoAsync(IReadOnlyList<BanGuiKafka> lo, CancellationToken ct)
        {
            if (lo == null)
            {
                throw new ArgumentNullException(nameof(lo));
            }

            if (lo.Count == 0)
            {
                return;
            }

            IProducer<string, byte[]> p = LayProducer();
            List<Task> cho = new List<Task>(lo.Count);
            foreach (BanGuiKafka b in lo)
            {
                cho.Add(p.ProduceAsync(b.Topic, TaoMessage(b), ct));
            }

            try
            {
                await Task.WhenAll(cho);
            }
            catch (Exception)
            {
                // Cho het cac ban ghi con lai ket thuc (thanh cong hay that bai) roi moi nem: khong de ban nao treo ngoai.
                foreach (Task t in cho)
                {
                    try
                    {
                        await t;
                    }
                    catch (Exception)
                    {
                        // Loi cua tung ban ghi da nam trong Task.WhenAll.
                    }
                }

                throw;
            }
        }

        /// <summary>Gui mot ban ghi (vd chep sang .dlt) va cho xac nhan.</summary>
        public Task GuiAsync(BanGuiKafka ban, CancellationToken ct)
        {
            if (ban == null)
            {
                throw new ArgumentNullException(nameof(ban));
            }

            return GuiLoAsync(new List<BanGuiKafka> { ban }, ct);
        }

        /// <summary>Kafka con tra loi khong (hoi metadata cua cum). Nem KafkaException neu khong.</summary>
        public void KiemTra(TimeSpan choToiDa)
        {
            IProducer<string, byte[]> p = LayProducer();
            using (IAdminClient admin = new DependentAdminClientBuilder(p.Handle).Build())
            {
                admin.GetMetadata(choToiDa);
            }
        }

        /// <summary>Message cua Confluent.Kafka tu mot ban gui (ham thuan — test duoc).</summary>
        public static Message<string, byte[]> TaoMessage(BanGuiKafka b)
        {
            if (b == null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            Message<string, byte[]> m = new Message<string, byte[]>
            {
                Key = b.Khoa,
                Value = b.NoiDung,
            };
            if (b.Header != null && b.Header.Count > 0)
            {
                m.Headers = new Headers();
                foreach (KeyValuePair<string, string> h in b.Header)
                {
                    m.Headers.Add(h.Key, Encoding.UTF8.GetBytes(h.Value));
                }
            }

            return m;
        }

        private IProducer<string, byte[]> LayProducer()
        {
            lock (_khoa)
            {
                if (_producer != null && _hong)
                {
                    // Loi nghiem trong (vd producer bi thay the): dung lai tu dau, ban ghi chua xac nhan se duoc gui lai.
                    _producer.Dispose();
                    _producer = null;
                    _hong = false;
                }

                if (_producer == null)
                {
                    _producer = new ProducerBuilder<string, byte[]>(TaoCauHinh(_options))
                        .SetErrorHandler(LoiKafka)
                        .Build();
                }

                return _producer;
            }
        }

        private void LoiKafka(IProducer<string, byte[]> p, Error loi)
        {
            if (loi.IsFatal)
            {
                _hong = true;
                _logger.LogError("Kafka (producer event): loi nghiem trong, se tao lai producer: {Loi}", loi.Reason);
            }
            else
            {
                _logger.LogWarning("Kafka (producer event): chua toi duoc ({Loi})", loi.Reason);
            }
        }

        public void Dispose()
        {
            lock (_khoa)
            {
                if (_producer != null)
                {
                    try
                    {
                        _producer.Flush(TimeSpan.FromSeconds(10));
                    }
                    catch (KafkaException ex)
                    {
                        _logger.LogWarning(ex, "Kafka (producer event): khong day het bo dem luc tat service");
                    }

                    _producer.Dispose();
                    _producer = null;
                }
            }
        }
    }
}
