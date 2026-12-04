using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.BuildingBlocks.Persistence.Jobs
{
    /// <summary>Dang ky bo chay viec nen (kien truc 3.46) va handler tung loai viec.</summary>
    public static class JobServiceCollectionExtensions
    {
        /// <summary>
        /// Bat bo chay viec nen cho service. DbContext phai ApplyConfiguration(new BackgroundJobConfiguration()); service
        /// phai dang ky ISettings (doc jobs.lease, jobs.max_attempts, jobs.worker_idle).
        /// </summary>
        public static IServiceCollection AddBackgroundJobs<TDbContext>(this IServiceCollection services)
            where TDbContext : DbContext
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (!services.Contains(ServiceDescriptor.Singleton(TimeProvider.System)))
            {
                services.AddSingleton(TimeProvider.System);
            }

            services.AddHostedService<JobWorker<TDbContext>>();
            return services;
        }

        /// <summary>Them handler cho mot loai viec. SCOPED: handler dung chung DbContext cua scope worker tao.</summary>
        public static IServiceCollection AddJobHandler<THandler>(this IServiceCollection services)
            where THandler : class, IJobHandler
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddScoped<IJobHandler, THandler>();
            return services;
        }
    }
}
