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
    /// Chi la TIN HIEU danh thuc ban nhan lenh. Yeu cau "doi chieu toan bo" luu BEN o bang reconcile_requests (nhieu ban ledger:
    /// ban nhan lenh co the khong lay duoc khoa job — kiem-nhieu-ban 5.11), khong con co trong RAM.
    /// </summary>
    public sealed class DoiSoatTrigger : IDisposable
    {
        private readonly SemaphoreSlim _danhThuc = new SemaphoreSlim(0, 1);

        public void Goi()
        {
            try
            {
                _danhThuc.Release();
            }
            catch (SemaphoreFullException)
            {
                // da co mot lan goi dang cho — gop lai
            }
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

        /// <summary>Co yeu cau cua admin dang cho: nhin lai sau khoang nay (ban lay duoc khoa job se lam).</summary>
        private static readonly TimeSpan ThuLaiYeuCau = TimeSpan.FromSeconds(5);

        private async Task<bool> CoYeuCauAsync(CancellationToken ct)
        {
            try
            {
                return await _doiSoat.CoYeuCauToanBoAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Khong doc duoc yeu cau doi chieu toan bo — cho het chu ky");
                return false;
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await _doiSoat.ChayAsync(false, stoppingToken);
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
                    // Het chu ky HOAC admin bam "doi soat ngay" — cai nao den truoc. Con yeu cau cua admin chua lam (ban khac dang giu
                    // khoa job, hoac chua co ngay nao khep): thu lai sau vai giay chu khong cho het ca chu ky.
                    bool conYeuCau = await CoYeuCauAsync(stoppingToken);
                    using (CancellationTokenSource ket = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                    {
                        Task cho = conYeuCau
                            ? Task.Delay(ThuLaiYeuCau, ket.Token)
                            : ChoTheoSetting.ChoAsync(_settings, SettingKeys.LedgerReconcileInterval, ket.Token);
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
