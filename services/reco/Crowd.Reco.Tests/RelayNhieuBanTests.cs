using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Crowd.Reco.Infrastructure.Redis;
using Crowd.Testing;
using StackExchange.Redis;
using Xunit;

namespace Crowd.Reco.Tests
{
    /// <summary>
    /// Relay hanh vi khi chay nhieu ban / pod bi thay (kiem-nhieu-ban 5.4) tren Redis THAT (can DATN_TEST_REDIS, khong co thi bo qua).
    /// </summary>
    public sealed class RelayNhieuBanTests
    {
        private static async Task<(ConnectionMultiplexer Kn, RecoRedis Redis)> MoAsync()
        {
            ConnectionMultiplexer kn = await ConnectionMultiplexer.ConnectAsync(RedisTest.MayChu + ",allowAdmin=true");
            await kn.GetDatabase().KeyDeleteAsync(RecoRedis.Stream);
            RecoRedis redis = new RecoRedis(kn);
            await redis.TaoNhomRelayAsync();
            return (kn, redis);
        }

        [RedisFact]
        public async Task Muc_cua_pod_da_chet_duoc_pod_khac_nhan_lai_xu_ly_va_xoa_khoi_stream()
        {
            (ConnectionMultiplexer kn, RecoRedis redis) = await MoAsync();
            using (kn)
            {
                for (int i = 0; i < 5; i++)
                {
                    await redis.GhiHanhViAsync("{\"i\":" + i + "}");
                }

                // Pod A doc 5 muc roi chet (khong ACK). Ten consumer co PID/pod nen pod thay the mang ten KHAC.
                StreamEntry[] cuaA = await redis.DocLoAsync("pod-a-1", 10, false);
                Assert.Equal(5, cuaA.Length);

                // Pod B (ten khac): doc muc cua minh → khong co; muc moi → khong co; chi XAUTOCLAIM moi lay duoc.
                Assert.Empty(await redis.DocLoAsync("pod-b-2", 10, true));
                Assert.Empty(await redis.DocLoAsync("pod-b-2", 10, false));

                await Task.Delay(250);
                KeyValuePair<RedisValue, StreamEntry[]> nhan = await redis.NhanLaiAsync("pod-b-2", TimeSpan.FromMilliseconds(200), "0-0", 100);
                Assert.Equal(5, nhan.Value.Length);

                await redis.XacNhanAsync(nhan.Value.Select(x => x.Id).ToArray());

                // Stream het sach: khong con muc cho, khong con muc nao trong stream (khong phinh).
                IDatabase db = kn.GetDatabase();
                Assert.Equal(0, (await db.StreamPendingAsync(RecoRedis.Stream, RecoRedis.NhomRelay)).PendingMessageCount);
                Assert.Equal(0, await db.StreamLengthAsync(RecoRedis.Stream));

                // Consumer cua pod A (khong con muc cho) bi don; pod B van song nen duoc giu.
                await Task.Delay(50);
                Assert.True(await redis.XoaConsumerChetAsync(TimeSpan.FromMilliseconds(20)) >= 1);
            }
        }

        [RedisFact]
        public async Task Hai_pod_cung_nhan_lai_moi_muc_chi_ve_mot_pod()
        {
            (ConnectionMultiplexer kn, RecoRedis redis) = await MoAsync();
            using (kn)
            {
                for (int i = 0; i < 20; i++)
                {
                    await redis.GhiHanhViAsync("{\"i\":" + i + "}");
                }

                Assert.Equal(20, (await redis.DocLoAsync("pod-chet", 100, false)).Length);
                await Task.Delay(250);

                // Hai pod song cung XAUTOCLAIM mot luc: moi muc chi ve mot pod (khong xu ly trung).
                Task<KeyValuePair<RedisValue, StreamEntry[]>> b = redis.NhanLaiAsync("pod-b", TimeSpan.FromMilliseconds(200), "0-0", 100);
                Task<KeyValuePair<RedisValue, StreamEntry[]>> c = redis.NhanLaiAsync("pod-c", TimeSpan.FromMilliseconds(200), "0-0", 100);
                await Task.WhenAll(b, c);

                HashSet<string> ids = new HashSet<string>();
                foreach (StreamEntry e in b.Result.Value.Concat(c.Result.Value))
                {
                    Assert.True(ids.Add(e.Id.ToString()), "Muc " + e.Id + " ve ca hai pod");
                }

                Assert.Equal(20, ids.Count);
            }
        }
    }
}
