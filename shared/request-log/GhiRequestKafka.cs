using System;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>Cau hinh muc "RequestLog".</summary>
    public sealed class RequestLogOptions
    {
        public const string SectionName = "RequestLog";

        /// <summary>Dia chi Kafka (vd "kafka:9092"). Rong = khong ghi lich su (test don vi, chay le mot service).</summary>
        public string KafkaBootstrap { get; set; } = string.Empty;

        /// <summary>Topic chung cua moi service.</summary>
        public string Topic { get; set; } = "request-log";

        /// <summary>
        /// Tran mot message (byte): 64 MiB. Phai khop message.max.bytes cua broker, max.message.bytes cua topic va
        /// receive.message.max.bytes cua consumer (admin). Du cho body request nguyen van (Kestrel gioi han 30 MB) cong
        /// ban sao phan hoi toi da 16 MiB (BoGomBody.TranPhanHoi) cong header; vuot (hiem) thi ThanhByte xu ly.
        /// </summary>
        public int MaxMessageBytes { get; set; } = 67108864;
    }

    /// <summary>Noi nhan ban ghi lich su request. Khong bao gio chan / nem loi vao luong nghiep vu.</summary>
    public interface IGhiRequest
    {
        void Ghi(BanGhiRequest banGhi);
    }

    /// <summary>Khong cau hinh Kafka: bo qua (test, chay le).</summary>
    public sealed class KhongGhiRequest : IGhiRequest
    {
        public void Ghi(BanGhiRequest banGhi)
        {
        }
    }

    /// <summary>
    /// Day ban ghi vao Kafka (kien truc 3.56). Kafka la hang doi BEN VUNG giua service va ClickHouse: ClickHouse sap,
    /// ban ghi nam trong Kafka (giu 7 ngay) cho toi khi ClickHouse doc lai; service khong phai giu gi.
    ///
    /// Producer:
    ///   - acks=all + idempotence: broker ghi xong moi tinh la gui; gui lai khong nhan doi.
    ///   - message.timeout.ms = 0 (khong het han): Kafka sap thi ban ghi CHO trong bo dem cua librdkafka va tu gui lai
    ///     khi Kafka len, khong tu bo sau 5 phut nhu mac dinh.
    ///   - Bo dem day (Kafka sap rat lau) → Produce nem QueueFull: ghi log Error kem id ban ghi, khong chan request.
    ///   - Gui khong dong bo (Produce + callback): request khong cho Kafka.
    ///   - Khoa message = correlation_id: moi ban ghi cua mot thao tac vao cung partition, giu thu tu.
    /// </summary>
    public sealed class GhiRequestKafka : IGhiRequest, IDisposable
    {
        private readonly IProducer<string, byte[]> _producer;
        private readonly string _topic;
        private readonly int _tran;
        private readonly ILogger<GhiRequestKafka> _logger;

        public GhiRequestKafka(IOptions<RequestLogOptions> options, ILogger<GhiRequestKafka> logger)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            RequestLogOptions o = options.Value;
            if (string.IsNullOrWhiteSpace(o.KafkaBootstrap))
            {
                throw new InvalidOperationException("Thieu RequestLog:KafkaBootstrap.");
            }

            ProducerConfig cfg = new ProducerConfig
            {
                BootstrapServers = o.KafkaBootstrap,
                Acks = Acks.All,
                EnableIdempotence = true,
                MessageTimeoutMs = 0,
                LingerMs = 20,
                CompressionType = CompressionType.Lz4,
                MessageMaxBytes = o.MaxMessageBytes,
                ClientId = "crowd-request-log",
            };

            _producer = new ProducerBuilder<string, byte[]>(cfg)
                .SetErrorHandler(LoiKafka)
                .Build();
            _topic = o.Topic;
            _tran = o.MaxMessageBytes;
            _logger = logger;
        }

        public void Ghi(BanGhiRequest banGhi)
        {
            if (banGhi == null)
            {
                throw new ArgumentNullException(nameof(banGhi));
            }

            try
            {
                byte[] noiDung = ThanhByte(banGhi, _tran);
                Message<string, byte[]> m = new Message<string, byte[]>
                {
                    Key = banGhi.CorrelationId.Length > 0 ? banGhi.CorrelationId : banGhi.Id,
                    Value = noiDung,
                };
                string id = banGhi.Id;
                _producer.Produce(_topic, m, ketQua => DaGui(ketQua, id));
            }
            catch (ProduceException<string, byte[]> ex)
            {
                _logger.LogError(ex, "Lich su request: KHONG dua duoc ban ghi {Id} vao Kafka ({Loi}) — mat ban ghi nay", banGhi.Id, ex.Error.Reason);
            }
            catch (KafkaException ex)
            {
                _logger.LogError(ex, "Lich su request: loi Kafka voi ban ghi {Id} — mat ban ghi nay", banGhi.Id);
            }
        }

        /// <summary>
        /// JSON cua ban ghi, vua tran message. Body request LUON giu nguyen van khi con vua; vuot tran (hiem: JSON escape
        /// lam body phong to, vd body day ky tu dieu khien) → bo noi dung PHAN HOI dang chu truoc, roi moi toi request —
        /// giu hash + kich thuoc (LoaiBody.VanBanLon): van con ban ghi lam bang chung thay vi mat ca ban ghi.
        /// Ham thuan — test duoc.
        /// </summary>
        public static byte[] ThanhByte(BanGhiRequest banGhi, int tran)
        {
            if (banGhi == null)
            {
                throw new ArgumentNullException(nameof(banGhi));
            }

            // Chua 64 KB cho khoa, header message cua Kafka.
            int gioiHan = tran - 65536;
            byte[] b = JsonSerializer.SerializeToUtf8Bytes(banGhi, HeaderJson.TuyChon);
            if (b.Length > gioiHan && BoNoiDung(banGhi.Response.Body))
            {
                b = JsonSerializer.SerializeToUtf8Bytes(banGhi, HeaderJson.TuyChon);
            }

            if (b.Length > gioiHan && BoNoiDung(banGhi.Request.Body))
            {
                b = JsonSerializer.SerializeToUtf8Bytes(banGhi, HeaderJson.TuyChon);
            }

            // Van qua tran (chi con header qua lon): de Kafka tu choi va ghi log — khong cat header, bang chung phai nguyen ven.
            return b;
        }

        private static bool BoNoiDung(NoiDungBody body)
        {
            if (body.Text == null)
            {
                return false;
            }

            body.Text = null;
            body.Kind = LoaiBody.VanBanLon;
            return true;
        }

        private void DaGui(DeliveryReport<string, byte[]> ketQua, string id)
        {
            if (ketQua.Error.IsError)
            {
                _logger.LogError("Lich su request: Kafka tu choi ban ghi {Id}: {Loi}", id, ketQua.Error.Reason);
            }
        }

        private void LoiKafka(IProducer<string, byte[]> p, Error loi)
        {
            if (loi.IsFatal)
            {
                _logger.LogError("Lich su request: loi Kafka nghiem trong: {Loi}", loi.Reason);
            }
            else
            {
                _logger.LogWarning("Lich su request: Kafka chua toi duoc ({Loi}) — ban ghi cho trong bo dem, tu gui lai", loi.Reason);
            }
        }

        /// <summary>Tat service: day not bo dem (toi da 10 giay) truoc khi dong.</summary>
        public void Dispose()
        {
            try
            {
                _producer.Flush(TimeSpan.FromSeconds(10));
            }
            catch (KafkaException ex)
            {
                _logger.LogWarning(ex, "Lich su request: khong day het bo dem luc tat service");
            }

            _producer.Dispose();
        }
    }
}
