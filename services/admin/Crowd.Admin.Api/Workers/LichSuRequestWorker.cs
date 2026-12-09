using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Confluent.Kafka;
using Crowd.Admin.Api.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Admin.Api.Workers
{
    /// <summary>Cau hinh muc "RequestLog" phia doc (cung muc voi phia ghi cua cac service).</summary>
    public sealed class RequestLogConsumerOptions
    {
        public const string SectionName = "RequestLog";

        /// <summary>Dia chi Kafka. Rong = khong doc (trang lich su request trong).</summary>
        public string KafkaBootstrap { get; set; } = string.Empty;

        public string Topic { get; set; } = "request-log";

        /// <summary>Nhom consumer cua admin-svc: offset da ghi xong luu o Kafka, nhieu ban sao admin chia partition.</summary>
        public string ConsumerGroup { get; set; } = "admin-request-log";

        /// <summary>Toi da bay nhieu message mot lo ghi ClickHouse.</summary>
        public int LoToiDa { get; set; } = 1000;

        /// <summary>Gom lo toi da bay lau (ms) roi ghi du chua du LoToiDa.</summary>
        public int GomToiDaMs { get; set; } = 1000;

        /// <summary>Khop RequestLogOptions.MaxMessageBytes phia ghi (64 MiB).</summary>
        public int MaxMessageBytes { get; set; } = 67108864;
    }

    /// <summary>
    /// Lich su request (kien truc 3.57): admin-svc DOC topic request-log (nhom consumer rieng) va ghi theo lo vao MOT bang
    /// ClickHouse admin.request_log.
    ///
    ///   - Gom toi da LoToiDa message hoac GomToiDaMs → doc tung message (DocBanGhiKafka) → ghi ca lo mot lenh INSERT.
    ///   - CHI commit offset SAU KHI ClickHouse ghi xong: admin / ClickHouse sap giua chung thi doc lai tu offset cu (it
    ///     nhat mot lan); ban ghi van nam an toan trong Kafka (giu 7 ngay).
    ///   - Ghi loi: thu lai CUNG lo vai lan (cung ma chong trung → ClickHouse khong nhan doi neu lan truoc thuc ra da
    ///     ghi); van loi thi tua lai offset dau lo, cho roi doc lai — khong giu lo qua lau (Kafka se coi consumer da chet).
    ///   - Message hong (khong phai JSON / thieu truong): ghi log Error KEM NGUYEN message goc (len Kibana) roi bo qua —
    ///     mot message hong khong chan ca topic.
    /// </summary>
    public sealed class LichSuRequestWorker : BackgroundService
    {
        private const int SoLanThuCungLo = 3;
        private static readonly TimeSpan ChoGiuaLanThu = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan ChoKhiKhoLoi = TimeSpan.FromSeconds(15);

        private readonly LichSuRequestStore _kho;
        private readonly RequestLogConsumerOptions _o;
        private readonly ILogger<LichSuRequestWorker> _logger;

        public LichSuRequestWorker(LichSuRequestStore kho, IOptions<RequestLogConsumerOptions> options, ILogger<LichSuRequestWorker> logger)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _kho = kho;
            _o = options.Value;
            _logger = logger;
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_kho.DaCauHinh || string.IsNullOrWhiteSpace(_o.KafkaBootstrap))
            {
                _logger.LogWarning("Lich su request: thieu AdminClickHouse:ConnectionString hoac RequestLog:KafkaBootstrap — khong doc topic");
                return Task.CompletedTask;
            }

            // Consume cua Confluent.Kafka la lenh chan: chay tren luong rieng, khong giu luong khoi dong cua host.
            return Task.Factory.StartNew(() => VongDocAsync(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        }

        private async Task VongDocAsync(CancellationToken stoppingToken)
        {
            ConsumerConfig cfg = new ConsumerConfig
            {
                BootstrapServers = _o.KafkaBootstrap,
                GroupId = _o.ConsumerGroup,
                ClientId = "admin-request-log",
                EnableAutoCommit = false,
                EnableAutoOffsetStore = false,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                MaxPartitionFetchBytes = _o.MaxMessageBytes,
                FetchMaxBytes = _o.MaxMessageBytes,
                ReceiveMessageMaxBytes = _o.MaxMessageBytes + 1048576,
            };

            using (IConsumer<string, byte[]> consumer = new ConsumerBuilder<string, byte[]>(cfg)
                .SetErrorHandler((c, loi) => _logger.LogWarning("Lich su request: Kafka loi ({Ma}): {Loi}", loi.Code, loi.Reason))
                .Build())
            {
                consumer.Subscribe(_o.Topic);
                _logger.LogInformation("Lich su request: doc topic {Topic} (nhom {Nhom}) → ClickHouse admin.request_log", _o.Topic, _o.ConsumerGroup);
                try
                {
                    while (!stoppingToken.IsCancellationRequested)
                    {
                        try
                        {
                            await MotLoAsync(consumer, stoppingToken);
                        }
                        catch (KafkaException ex)
                        {
                            // Vd commit sau khi partition vua chuyen sang ban admin khac: lo do se duoc doc lai (it nhat mot lan).
                            _logger.LogWarning(ex, "Lich su request: loi Kafka ({Loi}) — tiep tuc", ex.Error.Reason);
                            await Task.Delay(ChoGiuaLanThu, stoppingToken);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                }
                finally
                {
                    consumer.Close();
                }
            }
        }

        private async Task MotLoAsync(IConsumer<string, byte[]> consumer, CancellationToken stoppingToken)
        {
            List<ConsumeResult<string, byte[]>> tin = Gom(consumer, stoppingToken);
            if (tin.Count == 0)
            {
                return;
            }

            List<DongRequestLog> dong = new List<DongRequestLog>(tin.Count);
            foreach (ConsumeResult<string, byte[]> m in tin)
            {
                try
                {
                    dong.Add(DocBanGhiKafka.Doc(m.Message.Value));
                }
                catch (FormatException ex)
                {
                    _logger.LogError("Lich su request: message hong o {Topic}/{Partition}@{Offset} ({LyDo}) — bo qua. Message goc: {Goc}",
                        m.Topic, m.Partition.Value, m.Offset.Value, ex.Message, DocBanGhiKafka.ChoLog(m.Message.Value));
                }
            }

            string ma = MaChongTrung(tin);
            for (int lan = 1; ; lan++)
            {
                try
                {
                    await _kho.GhiLoAsync(dong, ma, stoppingToken);
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException && lan < SoLanThuCungLo)
                {
                    _logger.LogWarning(ex, "Lich su request: ghi ClickHouse loi (lan {Lan}) — thu lai cung lo", lan);
                    await Task.Delay(ChoGiuaLanThu, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Lich su request: ClickHouse chua ghi duoc lo {So} ban ghi — doc lai tu offset cu sau {Cho}",
                        tin.Count, ChoKhiKhoLoi);
                    TuaLai(consumer, tin);
                    await Task.Delay(ChoKhiKhoLoi, stoppingToken);
                    return;
                }
            }

            consumer.Commit(OffsetCommit(tin));
        }

        private List<ConsumeResult<string, byte[]>> Gom(IConsumer<string, byte[]> consumer, CancellationToken stoppingToken)
        {
            List<ConsumeResult<string, byte[]>> ds = new List<ConsumeResult<string, byte[]>>();
            DateTime het = DateTime.UtcNow.AddMilliseconds(_o.GomToiDaMs);
            while (ds.Count < _o.LoToiDa)
            {
                TimeSpan conLai = het - DateTime.UtcNow;
                if (conLai <= TimeSpan.Zero)
                {
                    break;
                }

                ConsumeResult<string, byte[]>? m;
                try
                {
                    m = consumer.Consume(conLai);
                }
                catch (ConsumeException ex)
                {
                    _logger.LogWarning(ex, "Lich su request: khong doc duoc message ({Loi})", ex.Error.Reason);
                    break;
                }

                stoppingToken.ThrowIfCancellationRequested();
                if (m == null)
                {
                    break;
                }

                if (m.IsPartitionEOF || m.Message == null)
                {
                    continue;
                }

                ds.Add(m);
            }

            return ds;
        }

        /// <summary>Offset can commit: offset TIEP THEO cua message cuoi moi partition. Ham thuan — test duoc.</summary>
        public static List<TopicPartitionOffset> OffsetCommit(IReadOnlyList<ConsumeResult<string, byte[]>> tin)
        {
            Dictionary<TopicPartition, long> cuoi = new Dictionary<TopicPartition, long>();
            foreach (ConsumeResult<string, byte[]> m in tin)
            {
                long cu;
                if (!cuoi.TryGetValue(m.TopicPartition, out cu) || m.Offset.Value > cu)
                {
                    cuoi[m.TopicPartition] = m.Offset.Value;
                }
            }

            List<TopicPartitionOffset> ds = new List<TopicPartitionOffset>();
            foreach (KeyValuePair<TopicPartition, long> p in cuoi)
            {
                ds.Add(new TopicPartitionOffset(p.Key, new Offset(p.Value + 1)));
            }

            return ds;
        }

        /// <summary>
        /// Ma chong trung cua lo: "partition:offset dau-offset cuoi" moi partition. Ghi lai cung lo → cung ma → ClickHouse bo
        /// qua lan sau. Ham thuan — test duoc.
        /// </summary>
        public static string MaChongTrung(IReadOnlyList<ConsumeResult<string, byte[]>> tin)
        {
            SortedDictionary<int, long[]> khoang = new SortedDictionary<int, long[]>();
            foreach (ConsumeResult<string, byte[]> m in tin)
            {
                long[]? k;
                if (!khoang.TryGetValue(m.Partition.Value, out k))
                {
                    khoang[m.Partition.Value] = new long[] { m.Offset.Value, m.Offset.Value };
                }
                else
                {
                    k[0] = Math.Min(k[0], m.Offset.Value);
                    k[1] = Math.Max(k[1], m.Offset.Value);
                }
            }

            StringBuilder sb = new StringBuilder("request-log");
            foreach (KeyValuePair<int, long[]> p in khoang)
            {
                sb.Append('|').Append(p.Key.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(p.Value[0].ToString(CultureInfo.InvariantCulture)).Append('-')
                    .Append(p.Value[1].ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>Tua moi partition ve offset DAU lo de doc lai sau.</summary>
        private void TuaLai(IConsumer<string, byte[]> consumer, IReadOnlyList<ConsumeResult<string, byte[]>> tin)
        {
            Dictionary<TopicPartition, long> dau = new Dictionary<TopicPartition, long>();
            foreach (ConsumeResult<string, byte[]> m in tin)
            {
                long cu;
                if (!dau.TryGetValue(m.TopicPartition, out cu) || m.Offset.Value < cu)
                {
                    dau[m.TopicPartition] = m.Offset.Value;
                }
            }

            foreach (KeyValuePair<TopicPartition, long> p in dau)
            {
                try
                {
                    consumer.Seek(new TopicPartitionOffset(p.Key, new Offset(p.Value)));
                }
                catch (KafkaException ex)
                {
                    // Partition vua bi chia cho ban admin khac: ban do doc tu offset da commit — khong mat ban ghi.
                    _logger.LogWarning(ex, "Lich su request: khong tua lai duoc {Partition}", p.Key);
                }
            }
        }
    }
}
