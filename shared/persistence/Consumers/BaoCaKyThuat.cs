using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Contracts.Admin;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.BuildingBlocks.Persistence.Consumers
{
    /// <summary>
    /// Phat <c>ops.technical_alert</c> (email doi ky thuat, kien truc 3.74) DUNG MOT LAN cho mot khoa chong trung:
    /// ghi dau vet processed_events + dong outbox trong cung mot transaction (qua IIdempotencyGuard). Dung chung cho
    /// EventConsumer (RabbitMQ) va consumer Kafka (kien truc 3.75) — cung mot cach bao, cung mot luat.
    /// </summary>
    public static class BaoCaKyThuat
    {
        /// <summary>Ten service = phan truoc dau cham dau tien cua ten handler ("ledger-svc.project-graded" → "ledger-svc").</summary>
        public static string TenService(string tenHandler)
        {
            if (string.IsNullOrWhiteSpace(tenHandler))
            {
                throw new ArgumentException("ten handler khong duoc rong", nameof(tenHandler));
            }

            int i = tenHandler.IndexOf('.', StringComparison.Ordinal);
            return i > 0 ? tenHandler.Substring(0, i) : tenHandler;
        }

        /// <summary>Cat chuoi cho vua gioi han truong cua <c>ops.technical_alert</c>.</summary>
        public static string Cat(string s, int toiDa)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return s.Length > toiDa ? s.Substring(0, toiDa) : s;
        }

        /// <summary>Ca ky thuat (loai 2, kien truc 3.29 + 3.74) cua mot event: khoa = (handler, event goc).</summary>
        public static Task PhatAsync<TPayload>(
            IServiceScopeFactory scopeFactory,
            string tenHandler,
            EventEnvelope<TPayload> envelope,
            CaKyThuat ca,
            CancellationToken ct)
            where TPayload : class, IEventPayload
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            if (ca == null)
            {
                throw new ArgumentNullException(nameof(ca));
            }

            OpsTechnicalAlert payload = new OpsTechnicalAlert
            {
                // Khoa tat dinh: (handler, event goc) — cung mot event khong the thanh hai ca.
                CaseKey = tenHandler + ":" + envelope.EventId.ToString("D"),
                Source = TenService(tenHandler),
                Kind = ca.Loai,
                Title = Cat(ca.TieuDe, 300),
                Description = Cat(ca.MoTa, 1000),
                ProjectId = ca.ProjectId,
                UserId = ca.UserId,
                AmountVnd = ca.AmountVnd,
                SourceEventType = TPayload.EventType,
                SourceEventId = envelope.EventId,
            };

            return PhatTheoKhoaAsync(
                scopeFactory,
                envelope.EventId,
                tenHandler,
                payload,
                envelope.CorrelationId,
                envelope.EventId,
                new CaKyThuatException(ca),
                ct);
        }

        /// <summary>
        /// Phat mot <c>ops.technical_alert</c> da dung san. <paramref name="khoaChongTrung"/> + <paramref name="tenGuard"/>
        /// la khoa processed_events: goi lai voi cung hai gia tri thi KHONG phat lan nua.
        /// </summary>
        public static async Task PhatTheoKhoaAsync(
            IServiceScopeFactory scopeFactory,
            Guid khoaChongTrung,
            string tenGuard,
            OpsTechnicalAlert payload,
            Guid correlationId,
            Guid? causationId,
            Exception? goc,
            CancellationToken ct)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            using (IServiceScope scope = scopeFactory.CreateScope())
            {
                IIdempotencyGuard guard = scope.ServiceProvider.GetRequiredService<IIdempotencyGuard>();
                IOutboxWriter? outbox = scope.ServiceProvider.GetService<IOutboxWriter>();
                if (outbox == null)
                {
                    throw new InvalidOperationException("Service khong co outbox — khong bao duoc ca ky thuat.", goc);
                }

                await guard.XuLyMotLanAsync(
                        khoaChongTrung,
                        tenGuard,
                        token =>
                        {
                            outbox.Enqueue(EventEnvelope.Create(payload.Source, correlationId, payload, causationId));
                            return Task.CompletedTask;
                        },
                        ct)
                    .ConfigureAwait(false);
            }
        }
    }
}
