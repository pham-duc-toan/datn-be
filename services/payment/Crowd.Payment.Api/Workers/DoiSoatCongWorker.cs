using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Payment.Api.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Payment.Api.Workers
{
    /// <summary>Admin bam "doi soat ngay": danh thuc worker thay vi cho het chu ky. Kem ngay can doi soat LAI (cong gui
    /// file quyet toan bo sung / dieu chinh muon) — ngay da xong van chay lai duoc.</summary>
    public sealed class DoiSoatCongTrigger : IDisposable
    {
        private readonly SemaphoreSlim _danhThuc = new SemaphoreSlim(0, 1);
        private readonly ConcurrentDictionary<DateOnly, bool> _lamLai = new ConcurrentDictionary<DateOnly, bool>();

        public void Goi()
        {
            Goi(null);
        }

        public void Goi(DateOnly? ngayLamLai)
        {
            if (ngayLamLai.HasValue)
            {
                _lamLai.TryAdd(ngayLamLai.Value, true);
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

        public Task ChoAsync(CancellationToken ct)
        {
            return _danhThuc.WaitAsync(ct);
        }

        /// <summary>Lay (va xoa) cac ngay can doi soat lai, tang dan.</summary>
        public List<DateOnly> LayNgayLamLai()
        {
            List<DateOnly> ds = new List<DateOnly>();
            foreach (DateOnly d in _lamLai.Keys)
            {
                bool bo;
                if (_lamLai.TryRemove(d, out bo))
                {
                    ds.Add(d);
                }
            }

            ds.Sort();
            return ds;
        }

        public void Dispose()
        {
            _danhThuc.Dispose();
        }
    }

    /// <summary>Doi soat voi cong thanh toan theo ngay (kien truc 3.48).</summary>
    public sealed class DoiSoatCongWorker : BackgroundService
    {
        private readonly DoiSoatCongService _doiSoat;
        private readonly DoiSoatCongTrigger _trigger;
        private readonly ISettings _settings;
        private readonly ILogger<DoiSoatCongWorker> _logger;

        public DoiSoatCongWorker(DoiSoatCongService doiSoat, DoiSoatCongTrigger trigger, ISettings settings, ILogger<DoiSoatCongWorker> logger)
        {
            if (doiSoat == null)
            {
                throw new ArgumentNullException(nameof(doiSoat));
            }

            if (trigger == null)
            {
                throw new ArgumentNullException(nameof(trigger));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _doiSoat = doiSoat;
            _trigger = trigger;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await _doiSoat.ChayAsync(_trigger.LayNgayLamLai(), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Doi soat voi cong loi, thu lai vong sau");
                }

                try
                {
                    using (CancellationTokenSource ket = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                    {
                        Task cho = ChoTheoSetting.ChoAsync(_settings, SettingKeys.PaymentGatewayReconcileInterval, ket.Token);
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
