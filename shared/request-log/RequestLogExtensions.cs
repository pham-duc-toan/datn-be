using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.RequestLog
{
    public static class RequestLogExtensions
    {
        /// <summary>
        /// Dang ky noi ghi lich su request (kien truc 3.56). Co RequestLog:KafkaBootstrap → ghi vao Kafka; khong co → bo
        /// qua (test don vi, chay le mot service ngoai compose).
        /// </summary>
        public static IServiceCollection AddRequestLog(this IServiceCollection services, IConfiguration configuration)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            IConfigurationSection muc = configuration.GetSection(RequestLogOptions.SectionName);
            services.Configure<RequestLogOptions>(muc);
            services.AddHttpContextAccessor();
            RequestLogOptions o = new RequestLogOptions();
            muc.Bind(o);
            if (string.IsNullOrWhiteSpace(o.KafkaBootstrap))
            {
                services.AddSingleton<IGhiRequest, KhongGhiRequest>();
            }
            else
            {
                services.AddSingleton<GhiRequestKafka>();
                services.AddSingleton<IGhiRequest>(sp => sp.GetRequiredService<GhiRequestKafka>());
            }

            return services;
        }

        /// <summary>Gan bo ghi loi goi ra cho mot HttpClient goi BEN THU BA.</summary>
        public static IHttpClientBuilder AddRequestLogHandler(this IHttpClientBuilder builder, string tenService)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            return builder.AddHttpMessageHandler(sp => TaoHandler(sp, tenService));
        }

        /// <summary>Tao bo ghi loi goi ra (dung khi HttpClient khong qua IHttpClientFactory, vd AWSSDK).</summary>
        public static GhiRequestRaHandler TaoHandler(IServiceProvider sp, string tenService)
        {
            if (sp == null)
            {
                throw new ArgumentNullException(nameof(sp));
            }

            return new GhiRequestRaHandler(
                sp.GetRequiredService<IGhiRequest>(),
                tenService,
                sp.GetService<IHttpContextAccessor>(),
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("Crowd.RequestLog"));
        }

        /// <summary>Middleware ghi request vao — dat DAU TIEN trong ong xu ly.</summary>
        public static IApplicationBuilder UseRequestLog(this IApplicationBuilder app, string tenService, Func<HttpContext, string?>? dichDen)
        {
            if (app == null)
            {
                throw new ArgumentNullException(nameof(app));
            }

            return app.UseMiddleware<GhiRequestVaoMiddleware>(new GhiRequestVaoOptions(tenService, dichDen));
        }

        /// <summary>Kafka co duoc cau hinh khong (de service bao loi som neu bat buoc ghi).</summary>
        public static bool DaCauHinh(IOptions<RequestLogOptions> options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return !string.IsNullOrWhiteSpace(options.Value.KafkaBootstrap);
        }
    }
}
