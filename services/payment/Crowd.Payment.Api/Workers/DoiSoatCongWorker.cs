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

    /// <summary>
    /// CHI KHI SEED: cac lenh nap mau ma so cai phai co truoc vong doi soat dau tien. Payment va ledger seed song song
    /// luc stack moi dung; payment xong truoc thi vong dau thay so cai trong → bao "lech" gia va gui email ky thuat gia.
    /// Ledger seed trong MOT transaction, nen thay du cac lenh nap mau = ca bo seed so cai da commit.
    /// Ngoai che do seed danh sach rong → worker chay ngay nhu cu.
    /// </summary>
    public sealed class DoiSoatCongChoSeed
    {
        private readonly List<string> _thamChieu = new List<string>();

        public IReadOnlyList<string> ThamChieu
        {
            get { return _thamChieu; }
        }

        /// <summary>Goi trong khoi seed cua Program, truoc khi host chay worker.</summary>
        public void Cho(IEnumerable<string> thamChieu)
        {
            if (thamChieu == null)
            {
                throw new ArgumentNullException(nameof(thamChieu));
            }

            _thamChieu.AddRange(thamChieu);
        }
    }

    /// <summary>Doi soat voi cong thanh toan theo ngay (kien truc 3.48).</summary>
    public sealed class DoiSoatCongWorker : BackgroundService
    {
        private static readonly TimeSpan ChoSeedToiDa = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan ChoSeedBuoc = TimeSpan.FromSeconds(2);

        private readonly DoiSoatCongService _doiSoat;
        private readonly DoiSoatCongTrigger _trigger;
        private readonly DoiSoatCongChoSeed _choSeed;
        private readonly ISettings _settings;
        private readonly ILogger<DoiSoatCongWorker> _logger;

        public DoiSoatCongWorker(DoiSoatCongService doiSoat, DoiSoatCongTrigger trigger, DoiSoatCongChoSeed choSeed, ISettings settings, ILogger<DoiSoatCongWorker> logger)
        {
            if (choSeed == null)
            {
                throw new ArgumentNullException(nameof(choSeed));
            }

            _choSeed = choSeed;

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

        /// <summary>Cho so cai co du cac lenh nap mau (chi khi seed). Qua ChoSeedToiDa thi van chay, ghi canh bao.</summary>
        private async Task ChoSoCaiSeedAsync(CancellationToken ct)
        {
            IReadOnlyList<string> thamChieu = _choSeed.ThamChieu;
            if (thamChieu.Count == 0)
            {
                return;
            }

            DateTimeOffset het = DateTimeOffset.UtcNow + ChoSeedToiDa;
            while (DateTimeOffset.UtcNow < het)
            {
                try
                {
                    int co = await _doiSoat.DemNapTrongSoCaiAsync(thamChieu, ct);
                    if (co >= thamChieu.Count)
                    {
                        _logger.LogInformation("Doi soat payment ↔ so cai: so cai da seed xong ({So} lenh nap mau), bat dau vong dau", co);
                        return;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // ledger chua migrate xong (view chua co) / DB chua san sang — thu lai
                    _logger.LogDebug(ex, "Doi soat payment ↔ so cai: chua doc duoc so cai, cho seed");
                }

                await Task.Delay(ChoSeedBuoc, ct);
            }

            _logger.LogWarning("Doi soat payment ↔ so cai: sau {Phut} phut so cai van chua du lenh nap mau — van chay doi soat",
                ChoSeedToiDa.TotalMinutes);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await ChoSoCaiSeedAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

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
