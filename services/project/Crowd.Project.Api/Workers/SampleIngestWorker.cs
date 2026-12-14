using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Project.Api.Workers
{
    /// <summary>
    /// Chay nen: lay lan luot cac mau "queued" (file da upload / link nguon ngoai) va xu ly (SampleIngestor).
    /// Con mau thi lam tiep ngay; het mau thi nghi vai giay roi xem lai.
    ///
    /// Nhieu ban worker (K8s, kiem-nhieu-ban 5.3): KHONG dat lai mau processing luc khoi dong — pod moi len (cuon chieu, HPA) se
    /// cuop mau pod khac dang lam, hai pod cung xu ly mot mau. Moi mau co han thue (ingest_started_at + jobs.lease); mau
    /// processing qua han (ban truoc chet giua chung) duoc SampleIngestor.NhanViecAsync nhan lai nhu viec thuong.
    /// </summary>
    public sealed class SampleIngestWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SampleIngestWorker> _logger;
        private readonly ISettings _settings;

        public SampleIngestWorker(IServiceScopeFactory scopeFactory, ILogger<SampleIngestWorker> logger, ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                bool coViec = false;

                try
                {
                    using (IServiceScope scope = _scopeFactory.CreateScope())
                    {
                        SampleIngestor ingestor = scope.ServiceProvider.GetRequiredService<SampleIngestor>();
                        coViec = await ingestor.XuLyMotMauAsync(stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Worker nap mau loi, thu lai vong sau");
                }

                if (!coViec)
                {
                    try
                    {
                        await ChoTheoSetting.ChoAsync(_settings, SettingKeys.DatasetWorkerIdle, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
    }
}
