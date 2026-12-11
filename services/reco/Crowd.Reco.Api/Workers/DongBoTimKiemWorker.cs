using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Reco.Api.Services;
using Crowd.Reco.Domain;
using Crowd.Reco.Infrastructure.Search;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Crowd.Reco.Api.Workers
{
    /// <summary>
    /// Dong bo index tim kiem tu anh catalog trong RAM (kien truc 3.62). Anh catalog nap lai moi 30 giay va NGAY khi co
    /// event mo / dong du an; worker nay nhin anh moi (2 giay mot lan) roi ghi PHAN DOI: du an dang nhan bai co noi
    /// dung doi → ghi lai, du an het nhan bai / bien mat → xoa. Nhieu instance: chi instance giu khoa Redis
    /// "search:sync" ghi. Instance vua lay duoc khoa (hoac 10 phut mot lan) doi chieu TOAN BO voi index — xoa id thua.
    /// Khong doc CSDL nao: du lieu da co trong RAM.
    /// </summary>
    public sealed class DongBoTimKiemWorker : BackgroundService
    {
        public const string KhoaRedis = "search:sync";

        private static readonly TimeSpan ChuKy = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan HanKhoa = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan DoiChieuToanBo = TimeSpan.FromMinutes(10);

        private readonly EsTimKiem _es;
        private readonly CatalogGoiY _catalog;
        private readonly IConnectionMultiplexer _redis;
        private readonly TimeProvider _clock;
        private readonly ILogger<DongBoTimKiemWorker> _logger;
        private readonly string _toi = Environment.MachineName + "-" + Guid.NewGuid().ToString("N");

        private Dictionary<Guid, string> _daGhi = new Dictionary<Guid, string>();
        private DateTimeOffset _anhDaDongBo = DateTimeOffset.MinValue;
        private DateTimeOffset _doiChieuLuc = DateTimeOffset.MinValue;
        private bool _dangGiuKhoa;

        public DongBoTimKiemWorker(
            EsTimKiem es, CatalogGoiY catalog, IConnectionMultiplexer redis, TimeProvider clock, ILogger<DongBoTimKiemWorker> logger)
        {
            if (es == null)
            {
                throw new ArgumentNullException(nameof(es));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _es = es;
            _catalog = catalog;
            _redis = redis;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_es.CoCauHinh)
            {
                _logger.LogWarning("Chua cau hinh Search:Url — khong dong bo index tim kiem");
                return;
            }

            bool daBaoLoi = false;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await MotVongAsync(stoppingToken);
                    if (daBaoLoi)
                    {
                        _logger.LogInformation("Dong bo tim kiem chay lai binh thuong");
                        daBaoLoi = false;
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // ES / Redis sap: bo vong nay, lan sau doi chieu toan bo (khong biet lan ghi do da vao chua).
                    _daGhi = new Dictionary<Guid, string>();
                    _anhDaDongBo = DateTimeOffset.MinValue;
                    if (!daBaoLoi)
                    {
                        _logger.LogWarning(ex, "Dong bo index tim kiem loi — thu lai sau");
                        daBaoLoi = true;
                    }
                }

                try
                {
                    await Task.Delay(ChuKy, _clock, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task MotVongAsync(CancellationToken ct)
        {
            if (!_catalog.DaNap)
            {
                return;
            }

            IDatabase db = _redis.GetDatabase();
            bool giu = _dangGiuKhoa
                ? await db.LockExtendAsync(KhoaRedis, _toi, HanKhoa)
                : await db.LockTakeAsync(KhoaRedis, _toi, HanKhoa);
            if (!giu)
            {
                // Instance khac dang ghi: quen trang thai — khi lay lai khoa se doi chieu toan bo.
                _dangGiuKhoa = false;
                _daGhi = new Dictionary<Guid, string>();
                _anhDaDongBo = DateTimeOffset.MinValue;
                return;
            }

            _dangGiuKhoa = true;
            AnhCatalog anh = _catalog.Anh;
            DateTimeOffset bayGio = _clock.GetUtcNow();
            bool toanBo = _anhDaDongBo == DateTimeOffset.MinValue || bayGio - _doiChieuLuc > DoiChieuToanBo;
            if (!toanBo && anh.NapLuc == _anhDaDongBo)
            {
                return;
            }

            await _es.DamBaoChiMucAsync(ct);
            Dictionary<Guid, TaiLieuDuAn> moi = new Dictionary<Guid, TaiLieuDuAn>();
            foreach (DuAnGoiY p in anh.DuAn.Values)
            {
                if (p.Accepting)
                {
                    moi[p.Id] = TaiLieuDuAn.Tu(p, anh.ThongKe);
                }
            }

            List<TaiLieuDuAn> ghi = new List<TaiLieuDuAn>();
            foreach (TaiLieuDuAn t in moi.Values)
            {
                string? cu;
                if (toanBo || !_daGhi.TryGetValue(t.Id, out cu) || cu != t.DauVanTay)
                {
                    ghi.Add(t);
                }
            }

            HashSet<Guid> coTrongIndex = toanBo ? await _es.TatCaIdAsync(ct) : new HashSet<Guid>(_daGhi.Keys);
            List<Guid> xoa = coTrongIndex.Where(id => !moi.ContainsKey(id)).ToList();

            for (int i = 0; i < Math.Max(ghi.Count, xoa.Count); i += 500)
            {
                int loi = await _es.GhiLoAsync(ghi.Skip(i).Take(500).ToList(), xoa.Skip(i).Take(500).ToList(), ct);
                if (loi > 0)
                {
                    throw new TimKiemKhongSanSangException("Ghi index tim kiem loi " + loi + " dong");
                }
            }

            _daGhi = moi.ToDictionary(x => x.Key, x => x.Value.DauVanTay);
            _anhDaDongBo = anh.NapLuc;
            if (toanBo)
            {
                _doiChieuLuc = bayGio;
            }

            if (ghi.Count > 0 || xoa.Count > 0)
            {
                _logger.LogInformation(
                    "Dong bo tim kiem: ghi {Ghi}, xoa {Xoa} du an ({KieuDongBo})", ghi.Count, xoa.Count, toanBo ? "doi chieu toan bo" : "phan doi");
            }
        }
    }
}
