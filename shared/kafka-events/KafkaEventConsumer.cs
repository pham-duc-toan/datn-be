using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Confluent.Kafka;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    /// <summary>
    /// Nua NHAN cua event di bang Kafka (kien truc 3.75): doc mot topic bang consumer group rieng cua service, moi ban ghi
    /// chay handler DUNG MOT LAN trong transaction CSDL (IIdempotencyGuard + processed_events, giong EventConsumer RabbitMQ),
    /// va CHI COMMIT OFFSET SAU KHI CSDL da commit. Chet giua chung → doc lai tu offset cu, dau vet processed_events chan
    /// xu ly lan hai.
    ///
    /// Moi lo (toi da LoToiDa ban ghi / GomToiDaMs):
    ///   - tung ban ghi, THEO THU TU trong phan vung: doc envelope (sai hop dong → .dlt ngay) → <see cref="BoXuLyBanGhi"/>;
    ///   - CSDL sap → pause moi phan vung, cho CSDL song lai (van goi Consume de khong bi day khoi nhom), resume, thu lai
    ///     CHINH ban ghi do: KHONG bo ban ghi nao;
    ///   - loi mai trong khi CSDL song → chep sang "&lt;topic&gt;.dlt" kem header ly do (cho Kafka xac nhan), log Error,
    ///     phat ops.technical_alert (email doi ky thuat, moi ban ghi mot lan), roi di tiep;
    ///   - ca lo xong → commit offset mot lan.
    /// </summary>
    public sealed class KafkaEventConsumer<TDbContext, TPayload, THandler> : BackgroundService
        where TDbContext : DbContext
        where TPayload : class, IEventPayload
        where THandler : class, IEventProcessor<TPayload>
    {
        private readonly string _topic;
        private readonly string _tenHandler;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly KafkaEventOptions _o;
        private readonly KafkaEventProducer _dlt;
        private readonly ILogger<KafkaEventConsumer<TDbContext, TPayload, THandler>> _logger;

        public KafkaEventConsumer(
            string topic,
            string tenHandler,
            IServiceScopeFactory scopeFactory,
            IOptions<KafkaEventOptions> options,
            KafkaEventProducer dlt,
            ILogger<KafkaEventConsumer<TDbContext, TPayload, THandler>> logger)
        {
            if (string.IsNullOrWhiteSpace(topic))
            {
                throw new ArgumentException("topic khong duoc rong", nameof(topic));
            }

            if (string.IsNullOrWhiteSpace(tenHandler))
            {
                throw new ArgumentException("ten handler khong duoc rong", nameof(tenHandler));
            }

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (dlt == null)
            {
                throw new ArgumentNullException(nameof(dlt));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _topic = topic;
            _tenHandler = tenHandler;
            _scopeFactory = scopeFactory;
            _o = options.Value;
            _dlt = dlt;
            _logger = logger;
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Consume cua Confluent.Kafka la lenh chan: chay tren luong rieng, khong giu luong khoi dong cua host.
            return Task.Factory.StartNew(() => VongDocAsync(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        }

        private async Task VongDocAsync(CancellationToken stop)
        {
            ConsumerConfig cfg = new ConsumerConfig
            {
                BootstrapServers = _o.Bootstrap,
                GroupId = _tenHandler,
                ClientId = _tenHandler,
                EnableAutoCommit = false,
                EnableAutoOffsetStore = false,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                MaxPollIntervalMs = _o.MaxPollIntervalMs,
                SessionTimeoutMs = _o.SessionTimeoutMs,
            };

            using (IConsumer<string, byte[]> consumer = new ConsumerBuilder<string, byte[]>(cfg)
                .SetErrorHandler((c, loi) => _logger.LogWarning("Kafka {Nhom}: loi ({Ma}): {Loi}", _tenHandler, loi.Code, loi.Reason))
                .Build())
            {
                consumer.Subscribe(_topic);
                _logger.LogInformation("Kafka: nhom {Nhom} dang doc topic {Topic} (xu ly xong CSDL moi commit offset)", _tenHandler, _topic);
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            await MotLoAsync(consumer, stop);
                        }
                        catch (KafkaException ex)
                        {
                            // Vd commit sau khi phan vung vua chuyen sang ban khac: lo do se duoc doc lai (it nhat mot lan).
                            _logger.LogWarning(ex, "Kafka {Nhom}: loi ({Loi}) — tiep tuc", _tenHandler, ex.Error.Reason);
                            await Task.Delay(TimeSpan.FromSeconds(2), stop);
                        }
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                }
                finally
                {
                    consumer.Close();
                }
            }
        }

        private async Task MotLoAsync(IConsumer<string, byte[]> consumer, CancellationToken stop)
        {
            List<ConsumeResult<string, byte[]>> lo = Gom(consumer, stop);
            if (lo.Count == 0)
            {
                return;
            }

            List<TopicPartitionOffset> daXong = new List<TopicPartitionOffset>(lo.Count);
            foreach (ConsumeResult<string, byte[]> m in lo)
            {
                await XuLyMotBanGhiAsync(consumer, m, stop);
                daXong.Add(m.TopicPartitionOffset);
            }

            // CSDL da commit het (hoac ban ghi da nam an toan o .dlt): luc nay moi nho offset.
            consumer.Commit(QuyetDinhKafka.OffsetCanCommit(daXong));
        }

        private List<ConsumeResult<string, byte[]>> Gom(IConsumer<string, byte[]> consumer, CancellationToken stop)
        {
            List<ConsumeResult<string, byte[]>> ds = new List<ConsumeResult<string, byte[]>>();
            DateTime het = DateTime.UtcNow.AddMilliseconds(_o.GomToiDaMs);
            while (ds.Count < _o.LoToiDa)
            {
                TimeSpan conLai = het - DateTime.UtcNow;
                if (conLai <= TimeSpan.Zero && ds.Count > 0)
                {
                    break;
                }

                // Lo rong: cho toi 1 giay (de goi Consume dinh ky), co ban ghi roi thi chi cho toi het cua so gom.
                TimeSpan cho = ds.Count == 0 ? TimeSpan.FromSeconds(1) : conLai;
                ConsumeResult<string, byte[]>? m;
                try
                {
                    m = consumer.Consume(cho);
                }
                catch (ConsumeException ex)
                {
                    _logger.LogWarning(ex, "Kafka {Nhom}: khong doc duoc ban ghi ({Loi})", _tenHandler, ex.Error.Reason);
                    break;
                }

                stop.ThrowIfCancellationRequested();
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

        private async Task XuLyMotBanGhiAsync(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> m, CancellationToken stop)
        {
            EventEnvelope<TPayload> envelope;
            try
            {
                if (m.Message.Value == null)
                {
                    throw new EventContractException("Ban ghi khong co noi dung.");
                }

                envelope = EventEnvelope.Deserialize<TPayload>(m.Message.Value);
            }
            catch (EventContractException ex)
            {
                // Sai hop dong: thu lai bao nhieu lan cung sai → .dlt ngay.
                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaDead);
                await DayDltAsync(m, Guid.CreateVersion7(), QuyetDinhKafka.LoaiSaiHopDong, ex.Message, ex, stop);
                return;
            }

            // Span NHAN noi tiep span gui qua header traceparent cua ban ghi (giam sat 1a); handler chay BEN TRONG span.
            string? traceParentTin = null;
            byte[]? giaTriHeader;
            if (m.Message.Headers != null && m.Message.Headers.TryGetLastBytes(CrowdTelemetry.HeaderTraceParent, out giaTriHeader))
            {
                traceParentTin = TraceContext.DocGiaTriHeader(giaTriHeader);
            }

            Activity? span = TraceContext.BatDauNhan(
                _tenHandler + " process", "kafka", m.Topic, m.Topic, traceParentTin, envelope.CorrelationId);
            try
            {
                await XuLyEnvelopeAsync(consumer, m, envelope, stop);
            }
            finally
            {
                if (span != null)
                {
                    span.Dispose();
                }
            }
        }

        private async Task XuLyEnvelopeAsync(
            IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> m, EventEnvelope<TPayload> envelope, CancellationToken stop)
        {

            BoXuLyBanGhi bo = new BoXuLyBanGhi(
                token => ChayHandlerAsync(envelope, token),
                (ca, token) => BaoCaAsync(envelope, ca, token),
                token => KiemTraDbAsync(token),
                token => ChoDbSongAsync(consumer, token),
                (lan, token) => ChoThuLaiAsync(lan, token),
                _o.SoLanThuToiDa);

            KetQuaBanGhi kq = await bo.ChayAsync(stop);

            // Ket cuc cuoi cua ban ghi: xong / bo qua = ok; ca ky thuat va chep sang .dlt = dead (cac lan thu lai da dem "retry").
            bool thanhCong = kq.KetCuc == KetCucBanGhi.Xong || kq.KetCuc == KetCucBanGhi.BoQua;
            CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, thanhCong ? CrowdTelemetry.KetQuaOk : CrowdTelemetry.KetQuaDead);
            if (!thanhCong && kq.Loi != null)
            {
                TraceContext.DanhDauLoi(Activity.Current, kq.Loi);
            }

            switch (kq.KetCuc)
            {
                case KetCucBanGhi.BoQua:
                    _logger.LogInformation(
                        "Kafka {Nhom}: bo qua event {EventId} ({EventType}) o {Topic}/{Partition}@{Offset}: {LyDo}",
                        _tenHandler, envelope.EventId, TPayload.EventType, m.Topic, m.Partition.Value, m.Offset.Value, kq.LyDo);
                    break;
                case KetCucBanGhi.CaKyThuat:
                    _logger.LogError(
                        "Kafka {Nhom}: event {EventId} ({EventType}) la ca du lieu hong / code loi — da bao doi ky thuat: {TieuDe}",
                        _tenHandler, envelope.EventId, TPayload.EventType, kq.LyDo);
                    break;
                case KetCucBanGhi.DayDlt:
                    await DayDltAsync(m, envelope.CorrelationId, QuyetDinhKafka.LoaiLoiMai, kq.LyDo, kq.Loi, stop, envelope.EventId);
                    break;
                default:
                    break;
            }
        }

        private async Task ChayHandlerAsync(EventEnvelope<TPayload> envelope, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                IIdempotencyGuard guard = scope.ServiceProvider.GetRequiredService<IIdempotencyGuard>();
                THandler handler = scope.ServiceProvider.GetRequiredService<THandler>();
                bool vuaXuLy = await guard.XuLyMotLanAsync(
                    envelope.EventId,
                    _tenHandler,
                    token => handler.XuLyAsync(envelope, token),
                    ct);
                if (!vuaXuLy)
                {
                    _logger.LogInformation("Kafka {Nhom}: event {EventId} da xu ly tu truoc, bo qua", _tenHandler, envelope.EventId);
                }
            }
        }

        private Task BaoCaAsync(EventEnvelope<TPayload> envelope, CaKyThuat ca, CancellationToken ct)
        {
            return BaoCaKyThuat.PhatAsync(_scopeFactory, _tenHandler, envelope, ca, ct);
        }

        /// <summary>CSDL con tra loi khong: SELECT 1 (nem loi = dang sap).</summary>
        private async Task<bool> KiemTraDbAsync(CancellationToken ct)
        {
            try
            {
                using (IServiceScope scope = _scopeFactory.CreateScope())
                {
                    TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                    await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
                }

                return true;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
            {
                _logger.LogWarning(ex, "Kafka {Nhom}: CSDL khong tra loi", _tenHandler);
                return false;
            }
        }

        /// <summary>
        /// CSDL sap: pause moi phan vung, cho CSDL song lai roi resume. Van goi Consume (bo qua ket qua rong) de khong bi day
        /// khoi nhom; neu Consume tra mot ban ghi (phan vung moi sau khi can bang lai) thi tua ve va pause phan vung do —
        /// khong lam mat ban ghi nao.
        /// </summary>
        private async Task ChoDbSongAsync(IConsumer<string, byte[]> consumer, CancellationToken ct)
        {
            _logger.LogWarning("Kafka {Nhom}: CSDL sap — dung doc, giu nguyen offset, cho CSDL song lai", _tenHandler);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                TamDung(consumer);
                try
                {
                    ConsumeResult<string, byte[]>? r = consumer.Consume(_o.ChoKhiDbSap);
                    if (r != null && r.Message != null)
                    {
                        consumer.Pause(new List<TopicPartition> { r.TopicPartition });
                        consumer.Seek(r.TopicPartitionOffset);
                    }
                }
                catch (ConsumeException ex)
                {
                    _logger.LogWarning(ex, "Kafka {Nhom}: loi khi cho CSDL ({Loi})", _tenHandler, ex.Error.Reason);
                    await Task.Delay(_o.ChoKhiDbSap, ct);
                }

                if (await KiemTraDbAsync(ct))
                {
                    break;
                }
            }

            try
            {
                consumer.Resume(consumer.Assignment);
            }
            catch (KafkaException ex)
            {
                _logger.LogWarning(ex, "Kafka {Nhom}: khong resume duoc ngay ({Loi}) — Kafka se can bang lai", _tenHandler, ex.Error.Reason);
            }

            _logger.LogInformation("Kafka {Nhom}: CSDL da song lai — doc tiep", _tenHandler);
        }

        private void TamDung(IConsumer<string, byte[]> consumer)
        {
            try
            {
                List<TopicPartition> ds = consumer.Assignment;
                if (ds.Count > 0)
                {
                    consumer.Pause(ds);
                }
            }
            catch (KafkaException ex)
            {
                _logger.LogWarning(ex, "Kafka {Nhom}: khong pause duoc ({Loi})", _tenHandler, ex.Error.Reason);
            }
        }

        private Task ChoThuLaiAsync(int lan, CancellationToken ct)
        {
            TimeSpan toiDa = _o.ChoThuLaiToiDa;
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                ISettings? s = scope.ServiceProvider.GetService<ISettings>();
                if (s != null)
                {
                    toiDa = s.ThoiGian(SettingKeys.ConsumersRetryMaxDelay);
                }
            }

            TimeSpan cho = ThuLaiEvent.ChoTruocKhiThuLai(lan - 1, toiDa);
            CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaRetry);
            _logger.LogWarning("Kafka {Nhom}: xu ly ban ghi that bai (lan {Lan}/{ToiDa}), thu lai sau {Cho}", _tenHandler, lan, _o.SoLanThuToiDa, cho);
            return Task.Delay(cho, ct);
        }

        /// <summary>
        /// Chep ban ghi sang "&lt;topic&gt;.dlt" (cho Kafka xac nhan), ghi log Error, roi phat ops.technical_alert. Loi o
        /// bat ky buoc nao thi thu lai CHINH buoc do (CSDL sap thi cho song lai) — khong bo ban ghi: chua chep xong .dlt va
        /// bao xong thi offset chua duoc commit.
        /// </summary>
        private async Task DayDltAsync(
            ConsumeResult<string, byte[]> m,
            Guid correlationId,
            string loai,
            string lyDo,
            Exception? loi,
            CancellationToken stop,
            Guid? eventId = null)
        {
            string tenDlt = QuyetDinhKafka.TenDlt(m.Topic);
            _logger.LogError(
                loi,
                "Kafka {Nhom}: ban ghi {Topic}/{Partition}@{Offset} ({Loai}) khong xu ly duoc — chep sang {Dlt}: {LyDo}",
                _tenHandler, m.Topic, m.Partition.Value, m.Offset.Value, loai, tenDlt, lyDo);

            bool daChep = false;
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                try
                {
                    if (!daChep)
                    {
                        BanGuiKafka ban = new BanGuiKafka
                        {
                            Topic = tenDlt,
                            Khoa = m.Message.Key ?? string.Empty,
                            NoiDung = m.Message.Value ?? Array.Empty<byte>(),
                            Header = QuyetDinhKafka.HeaderDlt(m.Topic, m.Partition.Value, m.Offset.Value, _tenHandler, loai, lyDo, DateTimeOffset.UtcNow),
                        };
                        await _dlt.GuiAsync(ban, stop);
                        daChep = true;
                    }

                    OpsTechnicalAlert alert = new OpsTechnicalAlert
                    {
                        CaseKey = _tenHandler + ".dlt:" + m.Topic + ":" + m.Partition.Value + ":" + m.Offset.Value,
                        Source = BaoCaKyThuat.TenService(_tenHandler),
                        Kind = "ban_ghi_kafka_vao_dlt",
                        Title = "Một bản ghi sự kiện không xử lý được đã chuyển sang hàng lỗi",
                        Description = BaoCaKyThuat.Cat(
                            "Bản ghi ở " + m.Topic + " phân vùng " + m.Partition.Value + " vị trí " + m.Offset.Value
                            + (eventId.HasValue ? " (event " + eventId.Value.ToString("D") + ")" : string.Empty)
                            + " không xử lý được (" + (loai == QuyetDinhKafka.LoaiSaiHopDong ? "sai hợp đồng" : "lỗi kéo dài trong khi CSDL còn sống")
                            + "): " + lyDo + ". Đã chép sang topic " + tenDlt + " kèm lý do ở header; các bản ghi sau vẫn xử lý tiếp. "
                            + "Sửa nguyên nhân rồi phát lại từ " + tenDlt + " (xử lý lặp lại không trả tiền / ghi nhãn trùng).",
                            1000),
                        SourceEventType = TPayload.EventType,
                        SourceEventId = eventId,
                    };
                    await BaoCaKyThuat.PhatTheoKhoaAsync(
                        _scopeFactory,
                        QuyetDinhKafka.IdBanGhi(m.Topic, m.Partition.Value, m.Offset.Value),
                        _tenHandler + ".dlt",
                        alert,
                        correlationId,
                        eventId,
                        loi,
                        stop);
                    return;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && stop.IsCancellationRequested))
                {
                    _logger.LogWarning(ex, "Kafka {Nhom}: chua chep / bao duoc ban ghi loi {Topic}@{Offset} — thu lai (khong bo ban ghi)", _tenHandler, m.Topic, m.Offset.Value);
                    await Task.Delay(_o.ChoKhiDbSap, stop);
                }
            }
        }
    }
}
