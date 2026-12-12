using System;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    public static class KafkaEventsExtensions
    {
        /// <summary>
        /// Dang ky producer Kafka cho event (gate). Thieu <c>KafkaEvents:Bootstrap</c> thi dung ngay luc khoi dong: event
        /// cong link mang tien, khong co noi gui thi khong duoc chay.
        /// </summary>
        public static IServiceCollection AddKafkaEvents(this IServiceCollection services, IConfiguration configuration)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            IConfigurationSection muc = configuration.GetSection(KafkaEventOptions.SectionName);
            KafkaEventOptions o = new KafkaEventOptions();
            muc.Bind(o);
            if (string.IsNullOrWhiteSpace(o.Bootstrap))
            {
                throw new InvalidOperationException("Thieu KafkaEvents:Bootstrap trong cau hinh (dia chi Kafka, vd kafka:9092).");
            }

            services.Configure<KafkaEventOptions>(muc);
            services.TryAddSingleton<KafkaEventProducer>();
            return services;
        }

        /// <summary>
        /// Nghe mot topic Kafka thay cho <c>AddEventConsumer</c> (RabbitMQ). Goi SAU AddOutbox (can IIdempotencyGuard va
        /// IOutboxWriter de bao ca ky thuat).
        /// </summary>
        /// <param name="topic">Topic can doc, vd <c>gate.click-validated</c>.</param>
        /// <param name="tenHandler">
        /// Ten consumer group, dong thoi la ten handler trong processed_events — giu ten queue RabbitMQ cu
        /// (vd <c>ledger-svc.click-validated</c>); DOI TEN la mat dau vet chong trung va mat offset da commit.
        /// </param>
        public static IServiceCollection AddKafkaEventConsumer<TDbContext, TPayload, THandler>(
            this IServiceCollection services,
            IConfiguration configuration,
            string topic,
            string tenHandler)
            where TDbContext : DbContext
            where TPayload : class, IEventPayload
            where THandler : class, IEventProcessor<TPayload>
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            AddKafkaEvents(services, configuration);
            services.AddScoped<THandler>();
            services.AddHostedService(sp => new KafkaEventConsumer<TDbContext, TPayload, THandler>(
                topic,
                tenHandler,
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<IOptions<KafkaEventOptions>>(),
                sp.GetRequiredService<KafkaEventProducer>(),
                sp.GetRequiredService<ILogger<KafkaEventConsumer<TDbContext, TPayload, THandler>>>()));
            return services;
        }
    }
}
