using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Crowd.Reco.Api.Workers
{
    /// <summary>
    /// Canh bao Redis cua reco gan day (kien truc 3.61): moi phut doc INFO memory; dung > 80 % maxmemory thi log Error
    /// "RedisRecoGanDay" (Kibana loc theo chuoi nay). volatile-lru chi xoa khoa co han — neu khoa co han da het ma van
    /// day, lenh ghi stream reco:events se bi tu choi, nen phai biet truoc. Khong dat maxmemory thi bo qua.
    /// </summary>
    public sealed class RedisRamWorker : BackgroundService
    {
        public const double NguongCanhBao = 0.8;

        private static readonly TimeSpan ChuKy = TimeSpan.FromMinutes(1);

        private const string LuaInfo = "return redis.call('INFO', 'memory')";

        private readonly IConnectionMultiplexer _redis;
        private readonly TimeProvider _clock;
        private readonly ILogger<RedisRamWorker> _logger;

        public RedisRamWorker(IConnectionMultiplexer redis, TimeProvider clock, ILogger<RedisRamWorker> logger)
        {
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

            _redis = redis;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // INFO qua Lua: lenh INFO truc tiep bi thu vien chan neu khong bat che do admin.
                    RedisResult r = await _redis.GetDatabase().ScriptEvaluateAsync(LuaInfo);
                    long dung = DocSo(r.ToString(), "used_memory");
                    long toiDa = DocSo(r.ToString(), "maxmemory");
                    double tiLe = TiLe(dung, toiDa);
                    if (tiLe > NguongCanhBao)
                    {
                        _logger.LogError(
                            "RedisRecoGanDay: Redis cua goi y dung {Dung} / {ToiDa} byte ({TiLe:P0}) — tang maxmemory hoac giam han cache",
                            dung, toiDa, tiLe);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // Chi la canh bao: doc loi thi bo qua lan nay, KHONG lam dung dich vu.
                    _logger.LogWarning(ex, "Khong doc duoc INFO memory cua Redis goi y");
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

        /// <summary>Ti le dung / toi da; khong dat maxmemory (0) thi 0.</summary>
        public static double TiLe(long dung, long toiDa)
        {
            return toiDa <= 0 ? 0 : (double)dung / toiDa;
        }

        /// <summary>Doc "ten:so" tu ket qua INFO (moi dong mot truong); khong co thi 0.</summary>
        public static long DocSo(string? info, string ten)
        {
            if (string.IsNullOrEmpty(info))
            {
                return 0;
            }

            foreach (string dong in info.Split('\n'))
            {
                string d = dong.Trim();
                if (d.StartsWith(ten + ":", StringComparison.Ordinal))
                {
                    long v;
                    return long.TryParse(d.AsSpan(ten.Length + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
                }
            }

            return 0;
        }
    }
}
