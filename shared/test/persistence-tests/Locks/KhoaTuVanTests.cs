using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Testing;
using Xunit;

namespace Crowd.BuildingBlocks.Persistence.Tests.Locks
{
    /// <summary>
    /// Hai ban cung chay (kiem-nhieu-ban 5.5, 5.7, 5.9, 5.10): khoa tu van tren Postgres THAT. Can DATN_TEST_PG (xem
    /// PostgresTestSupport), khong co thi bo qua.
    /// </summary>
    public sealed class KhoaTuVanTests
    {
        [PostgresFact]
        public async Task Hai_ban_cung_thu_lay_khoa_chi_mot_ban_duoc()
        {
            await using (DbTam db = await PostgresTest.TaoDbAsync())
            {
                KhoaTuVan? a = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 42, CancellationToken.None);
                KhoaTuVan? b = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 42, CancellationToken.None);
                Assert.NotNull(a);
                Assert.Null(b);

                // Khoa khac khong dung nhau.
                KhoaTuVan? c = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 43, CancellationToken.None);
                Assert.NotNull(c);

                // Ban giu nha khoa → ban kia lay duoc.
                await a!.DisposeAsync();
                KhoaTuVan? b2 = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 42, CancellationToken.None);
                Assert.NotNull(b2);
                await b2!.DisposeAsync();
                await c!.DisposeAsync();
            }
        }

        [PostgresFact]
        public async Task Nhieu_ban_cung_chay_job_dinh_ky_chi_mot_ban_chay_moi_vong()
        {
            await using (DbTam db = await PostgresTest.TaoDbAsync())
            {
                int dangChay = 0;
                int lonNhat = 0;
                int soLanChay = 0;
                int soLanBo = 0;

                // 6 "ban" cung toi mot luc; viec mat 300 ms. Ban khong lay duoc khoa BO vong (nhu DlqMonitorWorker, DepositReconcileWorker).
                Task[] ban = Enumerable.Range(0, 6).Select(async _ =>
                {
                    await using (KhoaTuVan? khoa = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 7, CancellationToken.None))
                    {
                        if (khoa == null)
                        {
                            Interlocked.Increment(ref soLanBo);
                            return;
                        }

                        int n = Interlocked.Increment(ref dangChay);
                        int cu;
                        while ((cu = Volatile.Read(ref lonNhat)) < n)
                        {
                            Interlocked.CompareExchange(ref lonNhat, n, cu);
                        }

                        Interlocked.Increment(ref soLanChay);
                        await Task.Delay(300);
                        Interlocked.Decrement(ref dangChay);
                    }
                }).ToArray();
                await Task.WhenAll(ban);

                Assert.Equal(1, lonNhat);
                Assert.Equal(1, soLanChay);
                Assert.Equal(5, soLanBo);
            }
        }

        [PostgresFact]
        public async Task Buoc_khoi_dong_cua_nhieu_ban_chay_noi_tiep_khong_chong_nhau()
        {
            await using (DbTam db = await PostgresTest.TaoDbAsync())
            {
                int dangChay = 0;
                int lonNhat = 0;
                int daXong = 0;
                List<int> thuTuXong = new List<int>();
                object khoaList = new object();

                Task[] ban = Enumerable.Range(0, 5).Select(i => KhoaKhoiDong.ChayAsync(
                    db.ChuoiKetNoi,
                    Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
                    async () =>
                    {
                        int n = Interlocked.Increment(ref dangChay);
                        int cu;
                        while ((cu = Volatile.Read(ref lonNhat)) < n)
                        {
                            Interlocked.CompareExchange(ref lonNhat, n, cu);
                        }

                        await Task.Delay(150);
                        Interlocked.Decrement(ref dangChay);
                        Interlocked.Increment(ref daXong);
                        lock (khoaList)
                        {
                            thuTuXong.Add(i);
                        }
                    },
                    CancellationToken.None)).ToArray();
                await Task.WhenAll(ban);

                // Khong ban nao chay chong ban khac, va TAT CA deu chay xong (ban sau doi ban truoc roi moi chay — khong bi bo).
                Assert.Equal(1, lonNhat);
                Assert.Equal(5, daXong);
            }
        }

        [PostgresFact]
        public async Task Khoa_tu_nha_khi_ban_giu_bi_loi_giua_chung()
        {
            await using (DbTam db = await PostgresTest.TaoDbAsync())
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => KhoaKhoiDong.ChayAsync(
                    db.ChuoiKetNoi,
                    Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
                    () => throw new InvalidOperationException("loi giua chung"),
                    CancellationToken.None));

                KhoaTuVan? sau = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, KhoaKhoiDong.Ma, CancellationToken.None);
                Assert.NotNull(sau);
                await sau!.DisposeAsync();
            }
        }

        [PostgresFact]
        public async Task Cho_khoa_het_han_thi_nem_TimeoutException_khong_ket_vo_han()
        {
            await using (DbTam db = await PostgresTest.TaoDbAsync())
            {
                KhoaTuVan? giu = await KhoaTuVan.ThuLayAsync(db.ChuoiKetNoi, 99, CancellationToken.None);
                Assert.NotNull(giu);
                await Assert.ThrowsAsync<TimeoutException>(() => KhoaTuVan.LayCoChoAsync(
                    db.ChuoiKetNoi, 99, TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(100), null, CancellationToken.None));
                await giu!.DisposeAsync();
            }
        }
    }
}
