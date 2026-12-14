using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>Mot gia tri cua gauge: nhan (null = gauge khong nhan) va so do.</summary>
    public sealed class GiaTriGauge
    {
        public GiaTriGauge(string? nhan, long giaTri)
        {
            Nhan = nhan;
            GiaTri = giaTri;
        }

        public string? Nhan { get; }

        public long GiaTri { get; }
    }

    /// <summary>Cach doc so lieu: chay trong scope rieng, tra cac gia tri moi nhat.</summary>
    public delegate Task<IReadOnlyList<GiaTriGauge>> DocGauge(IServiceProvider dichVu, CancellationToken ct);

    /// <summary>
    /// Gauge DOC CSDL / kho ngoai ma KHONG cham kho do tren duong scrape.
    ///
    /// Vi sao: Prometheus keo /metrics moi 15 giay tu moi ban sao; neu moi lan keo lai dem bang thi so truy van ti le voi
    /// so ban sao × so nguoi xem dashboard, va mot lan dem cham lam cham ca endpoint. O day MOT tien trinh nen doc theo chu
    /// ky (mac dinh 15 giay) roi giu ket qua trong RAM; callback cua gauge chi tra gia tri da giu — khong I/O.
    ///
    /// Chua doc duoc lan nao (CSDL chua len) thi gauge CHUA co diem do (khong bao 0 gia). Doc loi thi giu gia tri cu va ghi
    /// canh bao; nguoi xem biet so cu qua canh bao "service khong doc duoc" thay vi thay so nhay ve 0.
    /// </summary>
    public sealed class CachedGaugeWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly string _ten;
        private readonly string? _tenNhan;
        private readonly DocGauge _doc;
        private readonly TimeSpan _chuKy;
        private readonly ILogger<CachedGaugeWorker> _logger;
        private readonly ObservableGauge<long> _gauge;

        // Doi nguyen khoi (tham chieu mang): callback doc khong can khoa.
        private volatile Measurement<long>[] _diemDo = Array.Empty<Measurement<long>>();

        public CachedGaugeWorker(
            IServiceScopeFactory scopeFactory,
            ILogger<CachedGaugeWorker> logger,
            string ten,
            string moTa,
            string donVi,
            string? tenNhan,
            DocGauge doc,
            TimeSpan chuKy)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            if (string.IsNullOrWhiteSpace(ten))
            {
                throw new ArgumentException("ten gauge khong duoc rong", nameof(ten));
            }

            if (doc == null)
            {
                throw new ArgumentNullException(nameof(doc));
            }

            _scopeFactory = scopeFactory;
            _logger = logger;
            _ten = ten;
            _tenNhan = tenNhan;
            _doc = doc;
            _chuKy = chuKy;
            _gauge = CrowdTelemetry.Meter.CreateObservableGauge<long>(ten, DocDiemDo, donVi, moTa);
        }

        /// <summary>Gauge da tao (de test kiem ten).</summary>
        public ObservableGauge<long> Gauge
        {
            get { return _gauge; }
        }

        /// <summary>Doc ngay mot lan (test, hoac lan dau luc khoi dong).</summary>
        public async Task NapMotLanAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                IReadOnlyList<GiaTriGauge> giaTri = await _doc(scope.ServiceProvider, ct).ConfigureAwait(false);
                Measurement<long>[] moi = new Measurement<long>[giaTri.Count];
                for (int i = 0; i < giaTri.Count; i++)
                {
                    GiaTriGauge g = giaTri[i];
                    if (_tenNhan == null || g.Nhan == null)
                    {
                        moi[i] = new Measurement<long>(g.GiaTri);
                    }
                    else
                    {
                        moi[i] = new Measurement<long>(g.GiaTri, new KeyValuePair<string, object?>(_tenNhan, g.Nhan));
                    }
                }

                _diemDo = moi;
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await NapMotLanAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Khong doc duoc so lieu {Ten} — giu gia tri cu, thu lai sau {ChuKy}", _ten, _chuKy);
                }

                try
                {
                    await Task.Delay(_chuKy, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private IEnumerable<Measurement<long>> DocDiemDo()
        {
            return _diemDo;
        }
    }

    public static class CachedGaugeExtensions
    {
        /// <summary>Chu ky doc mac dinh: 15 giay (bang chu ky scrape thuong dung; cache nen moi lan scrape deu re).</summary>
        public static readonly TimeSpan ChuKyMacDinh = TimeSpan.FromSeconds(15);

        /// <summary>
        /// Dang ky gauge doc theo chu ky (xem <see cref="CachedGaugeWorker"/>).
        /// </summary>
        /// <param name="ten">Ten instrument kieu cham, vd "crowd.grading.pending" → crowd_grading_pending.</param>
        /// <param name="tenNhan">Ten nhan neu gauge co nhan (vd "kind"), khong thi null.</param>
        /// <param name="doc">Ham doc — chay trong scope rieng; PHAI re (dem theo chi muc, co chan tren).</param>
        public static IServiceCollection AddCrowdGauge(
            this IServiceCollection services,
            string ten,
            string moTa,
            string donVi,
            string? tenNhan,
            DocGauge doc,
            TimeSpan? chuKy = null)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            TimeSpan ck = chuKy ?? ChuKyMacDinh;
            services.AddSingleton<IHostedService>(sp => new CachedGaugeWorker(
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<ILogger<CachedGaugeWorker>>(),
                ten,
                moTa,
                donVi,
                tenNhan,
                doc,
                ck));
            return services;
        }
    }
}
