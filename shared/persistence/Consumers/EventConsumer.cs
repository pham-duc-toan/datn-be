using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Crowd.BuildingBlocks.Persistence.Consumers
{
    /// <summary>
    /// Nua NHAN cua bus: mot tien trinh nen nghe MOT queue, doc tung message
    /// thanh EventEnvelope, chay handler DUNG MOT LAN, roi ack.
    ///
    /// Topology tu khai bao khi khoi dong (idempotent):
    ///
    ///   datn.events (topic) ──routing key = eventType──► [queue]  (quorum)
    ///                                                      │ loi qua DeliveryLimit lan
    ///                                                      ▼
    ///   datn.dlx (direct) ──routing key = ten queue──► [queue.dlq]
    ///
    /// Ket cuc cua mot message (ba loai, kien truc 3.29):
    ///   - Thanh cong / da xu ly roi    → ack.
    ///   - LOAI 1 BoQuaEventException   → ack, log Information (ca binh thuong: doi
    ///                                    tuong da doi trang thai / da xoa).
    ///   - LOAI 2 CaKyThuatException    → du lieu hong / code loi, ket cuc tat dinh: log
    ///                                    Error + phat ops.technical_alert (email doi
    ///                                    ky thuat, mot lan cho moi event), ack.
    ///   - LOAI 3 loi khac (ky thuat)   → cho gian cach (1s, 3s, 9s...) roi nack +
    ///                                    requeue, thu lai toi DeliveryLimit lan roi
    ///                                    vao DLQ; lan cuoi log Error.
    ///   - Doc khong ra (sai hop dong)  → reject, vao DLQ NGAY. Thu lai vo ich.
    ///
    /// Khong bao gio drop im lang: moi message hoac duoc xu ly, hoac nam trong
    /// DLQ cho nguoi xem (VD-D-06).
    /// </summary>
    public sealed class EventConsumer<TDbContext, TPayload, THandler> : BackgroundService
        where TDbContext : DbContext
        where TPayload : class, IEventPayload
        where THandler : class, IEventProcessor<TPayload>
    {
        private readonly string _tenQueue;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly RabbitMqOptions _rabbit;
        private readonly EventConsumerOptions _options;
        private readonly ILogger<EventConsumer<TDbContext, TPayload, THandler>> _logger;

        private IConnection? _ketNoi;
        private IChannel? _kenh;

        public EventConsumer(
            string tenQueue,
            IServiceScopeFactory scopeFactory,
            IOptions<RabbitMqOptions> rabbit,
            IOptions<EventConsumerOptions> options,
            ILogger<EventConsumer<TDbContext, TPayload, THandler>> logger)
        {
            if (string.IsNullOrWhiteSpace(tenQueue))
            {
                throw new ArgumentException("ten queue khong duoc rong", nameof(tenQueue));
            }

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (rabbit == null)
            {
                throw new ArgumentNullException(nameof(rabbit));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _tenQueue = tenQueue;
            _scopeFactory = scopeFactory;
            _rabbit = rabbit.Value;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Chi can KET NOI THANH CONG MOT LAN. Sau do RabbitMQ.Client tu noi
            // lai va tu dang ky lai consumer khi broker restart
            // (AutomaticRecoveryEnabled mac dinh bat).
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await BatDauNgheAsync(stoppingToken).ConfigureAwait(false);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    TimeSpan choNoiLai = ChoNoiLai();
                    _logger.LogWarning(
                        ex,
                        "Consumer {Queue} chua noi duoc RabbitMQ, thu lai sau {Delay}",
                        _tenQueue,
                        choNoiLai);

                    await DongAsync().ConfigureAwait(false);

                    try
                    {
                        await Task.Delay(choNoiLai, stoppingToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }

            // Giu tien trinh song toi khi ung dung tat. Viec that nam o callback.
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // ung dung dang tat — binh thuong
            }
        }

        /// <summary>Setting consumers.reconnect_delay neu service co ISettings, khong thi EventConsumerOptions.</summary>
        private TimeSpan ChoNoiLai()
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                ISettings? s = scope.ServiceProvider.GetService<ISettings>();
                if (s != null)
                {
                    return s.ThoiGian(SettingKeys.ConsumersReconnectDelay);
                }
            }

            return _options.ReconnectDelay;
        }

        private async Task BatDauNgheAsync(CancellationToken ct)
        {
            ConnectionFactory factory = new ConnectionFactory();
            factory.HostName = _rabbit.Host;
            factory.Port = _rabbit.Port;
            factory.UserName = _rabbit.UserName;
            factory.Password = _rabbit.Password;
            factory.VirtualHost = _rabbit.VirtualHost;

            _ketNoi = await factory.CreateConnectionAsync(_tenQueue, ct).ConfigureAwait(false);
            _kenh = await _ketNoi.CreateChannelAsync(null, ct).ConfigureAwait(false);

            await KhaiBaoTopologyAsync(_kenh, ct).ConfigureAwait(false);

            // Prefetch lay tu setting he thong neu co (co tac dung khi noi lai / khoi dong lai).
            ushort prefetch = _options.PrefetchCount;
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                ISettings? s = scope.ServiceProvider.GetService<ISettings>();
                if (s != null)
                {
                    prefetch = (ushort)s.SoNguyen(SettingKeys.ConsumersPrefetchCount);
                }
            }

            await _kenh.BasicQosAsync(0, prefetch, false, ct).ConfigureAwait(false);

            AsyncEventingBasicConsumer consumer = new AsyncEventingBasicConsumer(_kenh);
            consumer.ReceivedAsync += KhiNhanMessageAsync;

            // autoAck: false — broker chi xoa message khi TA ack. Chet giua chung
            // thi message duoc giao lai cho lan sau.
            await _kenh.BasicConsumeAsync(_tenQueue, false, consumer, ct).ConfigureAwait(false);

            _logger.LogInformation(
                "Consumer {Queue} dang nghe {EventType}",
                _tenQueue,
                TPayload.EventType);
        }

        private async Task KhaiBaoTopologyAsync(IChannel kenh, CancellationToken ct)
        {
            await kenh.ExchangeDeclareAsync(
                    exchange: _rabbit.Exchange,
                    type: ExchangeType.Topic,
                    durable: true,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: ct)
                .ConfigureAwait(false);

            await kenh.ExchangeDeclareAsync(
                    exchange: _options.DeadLetterExchange,
                    type: ExchangeType.Direct,
                    durable: true,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: ct)
                .ConfigureAwait(false);

            string tenDlq = _tenQueue + ".dlq";

            await kenh.QueueDeclareAsync(
                    queue: tenDlq,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: ct)
                .ConfigureAwait(false);

            await kenh.QueueBindAsync(tenDlq, _options.DeadLetterExchange, _tenQueue, null, false, ct)
                .ConfigureAwait(false);

            // Quorum queue: sao chep an toan va, quan trong nhat o day, TU DEM so
            // lan giao lai. Vuot x-delivery-limit thi broker tu day sang DLX.
            Dictionary<string, object?> thamSo = new Dictionary<string, object?>();
            thamSo["x-queue-type"] = "quorum";
            thamSo["x-delivery-limit"] = _options.DeliveryLimit;
            thamSo["x-dead-letter-exchange"] = _options.DeadLetterExchange;
            thamSo["x-dead-letter-routing-key"] = _tenQueue;

            await kenh.QueueDeclareAsync(
                    queue: _tenQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: thamSo,
                    cancellationToken: ct)
                .ConfigureAwait(false);

            // Routing key = eventType: queue nay chi nhan dung MOT loai event.
            await kenh.QueueBindAsync(_tenQueue, _rabbit.Exchange, TPayload.EventType, null, false, ct)
                .ConfigureAwait(false);
        }

        private async Task KhiNhanMessageAsync(object sender, BasicDeliverEventArgs ea)
        {
            IChannel kenh = ((AsyncEventingBasicConsumer)sender).Channel;
            CancellationToken ct = ea.CancellationToken;

            EventEnvelope<TPayload> envelope;

            try
            {
                envelope = EventEnvelope.Deserialize<TPayload>(ea.Body.ToArray());
            }
            catch (EventContractException ex)
            {
                // Sai hop dong thi thu lai bao nhieu lan cung sai. Vao DLQ ngay.
                _logger.LogError(
                    ex,
                    "Queue {Queue}: message {MessageId} sai hop dong, dua vao DLQ",
                    _tenQueue,
                    ea.BasicProperties.MessageId);

                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaDead);
                await kenh.BasicRejectAsync(ea.DeliveryTag, false, ct).ConfigureAwait(false);
                return;
            }

            // Span NHAN noi tiep span gui qua header traceparent (khong co thi mo trace moi). Handler chay BEN TRONG span nay,
            // nen cau SQL va event handler phat tiep (outbox luu traceparent hien tai) deu nam chung trace.
            string? traceParentTin = TraceContext.DocTraceParent(ea.BasicProperties.Headers);
            Activity? span = TraceContext.BatDauNhan(
                _tenQueue + " process", "rabbitmq", _tenQueue, TPayload.EventType, traceParentTin, envelope.CorrelationId);
            try
            {
                await XuLyMotTinAsync(kenh, ea, envelope, ct).ConfigureAwait(false);
            }
            finally
            {
                if (span != null)
                {
                    span.Dispose();
                }
            }
        }

        /// <summary>Xu ly mot tin da doc duoc hop dong: handler chay dung mot lan roi ack / thu lai / DLQ (ba loai ket cuc).</summary>
        private async Task XuLyMotTinAsync(IChannel kenh, BasicDeliverEventArgs ea, EventEnvelope<TPayload> envelope, CancellationToken ct)
        {
            try
            {
                using (IServiceScope scope = _scopeFactory.CreateScope())
                {
                    IIdempotencyGuard guard = scope.ServiceProvider.GetRequiredService<IIdempotencyGuard>();
                    THandler handler = scope.ServiceProvider.GetRequiredService<THandler>();

                    // Ten queue lam ten handler trong processed_events: mot event co
                    // the duoc NHIEU queue cua cung service nghe, moi queue xu ly
                    // mot lan rieng.
                    bool vuaXuLy = await guard.XuLyMotLanAsync(
                            envelope.EventId,
                            _tenQueue,
                            token => handler.XuLyAsync(envelope, token),
                            ct)
                        .ConfigureAwait(false);

                    if (!vuaXuLy)
                    {
                        _logger.LogInformation(
                            "Queue {Queue}: event {EventId} da xu ly tu truoc, bo qua",
                            _tenQueue,
                            envelope.EventId);
                    }
                }

                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaOk);
                await kenh.BasicAckAsync(ea.DeliveryTag, false, ct).ConfigureAwait(false);
                return;
            }
            catch (BoQuaEventException ex)
            {
                // LOAI 1: ca binh thuong (doi tuong da doi trang thai / da xoa). Khong phai loi.
                _logger.LogInformation(
                    "Queue {Queue}: bo qua event {EventId} ({EventType}): {LyDo}",
                    _tenQueue,
                    envelope.EventId,
                    TPayload.EventType,
                    ex.Message);

                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaOk);
                await kenh.BasicAckAsync(ea.DeliveryTag, false, ct).ConfigureAwait(false);
                return;
            }
            catch (CaKyThuatException ex)
            {
                // LOAI 2: du lieu hong / code loi, thu lai vo ich. Phat ops.technical_alert roi ack; phat that bai thi roi xuong loai 3.
                try
                {
                    await BaoCaKyThuatAsync(envelope, ex.Ca, ct).ConfigureAwait(false);
                    _logger.LogError(
                        "Queue {Queue}: event {EventId} ({EventType}) la ca du lieu hong / code loi — da bao doi ky thuat: {TieuDe}. {MoTa}",
                        _tenQueue,
                        envelope.EventId,
                        TPayload.EventType,
                        ex.Ca.TieuDe,
                        ex.Ca.MoTa);

                    // Ket cuc tat dinh: khong xu ly duoc va khong the thu lai — dem la "dead" (da bao doi ky thuat).
                    CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaDead);
                    TraceContext.DanhDauLoi(Activity.Current, ex);
                    await kenh.BasicAckAsync(ea.DeliveryTag, false, ct).ConfigureAwait(false);
                    return;
                }
                catch (Exception loiBao)
                {
                    await ThatBaiAsync(kenh, ea, envelope.EventId, loiBao, ct).ConfigureAwait(false);
                    return;
                }
            }
            catch (Exception ex)
            {
                await ThatBaiAsync(kenh, ea, envelope.EventId, ex, ct).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// LOAI 3 — loi ky thuat: cho gian cach roi tra lai hang doi. Lan cuoi (broker se chuyen vao DLQ) ghi log
        /// Error de dev tim thay tren Kibana; cac lan truoc chi Warning.
        /// </summary>
        private async Task ThatBaiAsync(IChannel kenh, BasicDeliverEventArgs ea, Guid eventId, Exception ex, CancellationToken ct)
        {
            long daThatBai = ThuLaiEvent.SoLanDaThatBai(ea.BasicProperties.Headers);
            TraceContext.DanhDauLoi(Activity.Current, ex);
            if (ThuLaiEvent.LaLanCuoi(daThatBai, _options.DeliveryLimit))
            {
                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaDead);
                _logger.LogError(
                    ex,
                    "Queue {Queue}: event {EventId} ({EventType}) that bai {SoLan} lan — chuyen vao DLQ, can dev xu ly",
                    _tenQueue,
                    eventId,
                    TPayload.EventType,
                    daThatBai + 1);
            }
            else
            {
                CrowdTelemetry.GhiEventDaNhan(TPayload.EventType, CrowdTelemetry.KetQuaRetry);
                TimeSpan cho = ThuLaiEvent.ChoTruocKhiThuLai(daThatBai, ChoThuLaiToiDa());
                _logger.LogWarning(
                    ex,
                    "Queue {Queue}: xu ly event {EventId} that bai (lan {SoLan}), thu lai sau {Cho}",
                    _tenQueue,
                    eventId,
                    daThatBai + 1,
                    cho);

                try
                {
                    await Task.Delay(cho, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // ung dung dang tat: tra lai ngay
                }
            }

            await kenh.BasicNackAsync(ea.DeliveryTag, false, true, CancellationToken.None).ConfigureAwait(false);
        }

        /// <summary>Phat ops.technical_alert DUNG MOT LAN cho event nay (cung dau vet processed_events).</summary>
        private Task BaoCaKyThuatAsync(EventEnvelope<TPayload> envelope, CaKyThuat ca, CancellationToken ct)
        {
            return BaoCaKyThuat.PhatAsync(_scopeFactory, _tenQueue, envelope, ca, ct);
        }

        /// <summary>Setting consumers.retry_max_delay neu service co ISettings, khong thi EventConsumerOptions.</summary>
        private TimeSpan ChoThuLaiToiDa()
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                ISettings? s = scope.ServiceProvider.GetService<ISettings>();
                if (s != null)
                {
                    return s.ThoiGian(SettingKeys.ConsumersRetryMaxDelay);
                }
            }

            return _options.RetryMaxDelay;
        }

        private async Task DongAsync()
        {
            if (_kenh != null)
            {
                await _kenh.DisposeAsync().ConfigureAwait(false);
                _kenh = null;
            }

            if (_ketNoi != null)
            {
                await _ketNoi.DisposeAsync().ConfigureAwait(false);
                _ketNoi = null;
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken).ConfigureAwait(false);
            await DongAsync().ConfigureAwait(false);
        }
    }
}
