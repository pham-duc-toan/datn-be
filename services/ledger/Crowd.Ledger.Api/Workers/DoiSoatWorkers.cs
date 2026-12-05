using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Ledger.Api.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Workers
{
    /// <summary>
    /// Admin bam "doi soat ngay" (POST /ledger/admin/reconciliation/run): danh thuc worker doi soat thay vi cho
    /// het chu ky. Viec van chay trong worker (khong chay trong request HTTP), admin xem ket qua o GET.
    /// </summary>
    public sealed class DoiSoatTrigger : IDisposable
    {
        private readonly SemaphoreSlim _danhThuc = new SemaphoreSlim(0, 1);
        private int _toanBo;

        public void Goi(bool toanBo)
        {
            if (toanBo)
            {
                Interlocked.Exchange(ref _toanBo, 1);
            }

            try
            {
                _danhThuc.Release();
            }
            catch (SemaphoreFullException)
            {
                // da co mot lan goi dang cho — gop lai
            }
        }

        /// <summary>Lay va xoa co "doi chieu toan bo".</summary>
        public bool LayToanBo()
        {
            return Interlocked.Exchange(ref _toanBo, 0) == 1;
        }

        public Task ChoAsync(CancellationToken ct)
        {
            return _danhThuc.WaitAsync(ct);
        }

        public void Dispose()
        {
            _danhThuc.Dispose();
        }
    }

    /// <summary>Chep lan chuyen moi sang ban sao tren ClickHouse (kien truc 3.48).</summary>
    public sealed class ChepSoCaiWorker : BackgroundService
    {
        private readonly DoiSoatSoCaiService _doiSoat;
        private readonly ISettings _settings;
        private readonly ILogger<ChepSoCaiWorker> _logger;

        public ChepSoCaiWorker(DoiSoatSoCaiService doiSoat, ISettings settings, ILogger<ChepSoCaiWorker> logger)
        {
            if (doiSoat == null)
            {
                throw new ArgumentNullException(nameof(doiSoat));
            }

            _doiSoat = doiSoat;
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    int so = await _doiSoat.ChepAsync(stoppingToken);
                    if (so > 0)
                    {
                        _logger.LogDebug("Chep {So} lan chuyen sang kho doi soat", so);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // ClickHouse chet: ledger van chuyen tien binh thuong, chi ban sao tre — vong sau chep tiep tu moc.
                    _logger.LogError(ex, "Chep so cai sang kho doi soat loi, thu lai vong sau");
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.LedgerChCopyInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>Khep ngay, doi chieu toan bo dinh ky, quet tien treo (kien truc 3.48).</summary>
    public sealed class DoiSoatSoCaiWorker : BackgroundService
    {
        private readonly DoiSoatSoCaiService _doiSoat;
        private readonly DoiSoatTrigger _trigger;
        private readonly ISettings _settings;
        private readonly ILogger<DoiSoatSoCaiWorker> _logger;

        public DoiSoatSoCaiWorker(DoiSoatSoCaiService doiSoat, DoiSoatTrigger trigger, ISettings settings, ILogger<DoiSoatSoCaiWorker> logger)
        {
            if (doiSoat == null)
            {
                throw new ArgumentNullException(nameof(doiSoat));
            }

            _doiSoat = doiSoat;
            if (trigger == null)
            {
                throw new ArgumentNullException(nameof(trigger));
            }

            _trigger = trigger;
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await _doiSoat.ChayAsync(_trigger.LayToanBo(), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Doi soat so cai loi, thu lai vong sau");
                }

                try
                {
                    // Het chu ky HOAC admin bam "doi soat ngay" — cai nao den truoc.
                    using (CancellationTokenSource ket = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                    {
                        Task cho = ChoTheoSetting.ChoAsync(_settings, SettingKeys.LedgerReconcileInterval, ket.Token);
                        Task goi = _trigger.ChoAsync(ket.Token);
                        await Task.WhenAny(cho, goi);
                        ket.Cancel();
                        try
                        {
                            await Task.WhenAll(cho, goi);
                        }
                        catch (OperationCanceledException)
                        {
                            // task con lai bi huy — binh thuong
                        }
                    }

                    stoppingToken.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
