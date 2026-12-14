using System;
using System.Linq;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Observability;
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

            // Phep kiem san sang cho /health/ready: Kafka con nhan ket noi TCP khong. Chi canh bao ("degraded", van 200)
            // vi gate giu su kien trong Redis Stream khi Kafka sap (kien truc 3.75); dat Health:BrokerRequired=true neu muon
            // Kafka sap keo pod ra khoi load balancer. Dang ky MOT lan du AddKafkaEvents duoc goi nhieu lan.
            if (!services.Any(d => d.ServiceType == typeof(KafkaEventProducer)))
            {
                bool batBuoc = string.Equals(configuration["Health:BrokerRequired"], "true", StringComparison.OrdinalIgnoreCase);
                string bootstrap = o.Bootstrap;
                services.AddCrowdReadyCheck("kafka", async (sp, ct) =>
                {
                    string host;
                    int cong;
                    if (!KiemTraTcp.TachDiaChiDauTien(bootstrap, 9092, out host, out cong))
                    {
                        return "cau_hinh_kafka_sai";
                    }

                    bool noiDuoc = await KiemTraTcp.NoiDuocAsync(host, cong, TimeSpan.FromSeconds(1.5), ct).ConfigureAwait(false);
                    return noiDuoc ? null : "khong_ket_noi_duoc_kafka";
                }, batBuoc);
            }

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
