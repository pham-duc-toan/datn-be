using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Api.Workers;
using Crowd.Payment.Infrastructure.Persistence;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Crowd.Payment.Tests
{
    /// <summary>
    /// Payment chay NHIEU BAN (kiem-nhieu-ban 5.7, 5.11) tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua): doi soat lenh nap
    /// chi mot ban hoi cong thanh toan; yeu cau "doi soat lai ngay X" cua admin luu ben, khong mat khi ban khac giu khoa job.
    /// </summary>
    public sealed class NhieuBanTests
    {
        private sealed class DongHoGia : TimeProvider
        {
            public DateTimeOffset BayGio { get; set; } = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow()
            {
                return BayGio;
            }
        }

        private static ServiceProvider TaoDichVu(string chuoi)
        {
            ServiceCollection dv = new ServiceCollection();
            dv.AddDbContext<PaymentDbContext>(o => o.UseNpgsql(chuoi));
            return dv.BuildServiceProvider();
        }

        [PostgresFact]
        public async Task Hai_ban_payment_cung_doi_soat_lenh_nap_chi_mot_ban_goi_cong()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (ServiceProvider sp = TaoDichVu(tam.ChuoiKetNoi))
                {
                    DepositReconcileWorker a = new DepositReconcileWorker(
                        sp.GetRequiredService<IServiceScopeFactory>(), new SettingsStore(), NullLogger<DepositReconcileWorker>.Instance);
                    DepositReconcileWorker b = new DepositReconcileWorker(
                        sp.GetRequiredService<IServiceScopeFactory>(), new SettingsStore(), NullLogger<DepositReconcileWorker>.Instance);

                    int soLanGoiCong = 0;
                    TaskCompletionSource<bool> aDangGiu = new TaskCompletionSource<bool>();
                    TaskCompletionSource<bool> choA = new TaskCompletionSource<bool>();

                    // Ban A dang hoi cong (cham). Ban B toi cung luc: bo vong, KHONG hoi cong.
                    Task<int?> vongA = a.ChayVongAsync(async () =>
                    {
                        Interlocked.Increment(ref soLanGoiCong);
                        aDangGiu.SetResult(true);
                        await choA.Task;
                        return 2;
                    }, CancellationToken.None);
                    await aDangGiu.Task;

                    int? vongB = await b.ChayVongAsync(() =>
                    {
                        Interlocked.Increment(ref soLanGoiCong);
                        return Task.FromResult(5);
                    }, CancellationToken.None);
                    Assert.Null(vongB);

                    choA.SetResult(true);
                    Assert.Equal(2, await vongA);
                    Assert.Equal(1, soLanGoiCong);

                    // Het vong cua A: vong sau ban nao toi cung duoc.
                    Assert.Equal(7, await b.ChayVongAsync(() => Task.FromResult(7), CancellationToken.None));
                }
            }
        }

        [PostgresFact]
        public async Task Yeu_cau_lam_lai_ngay_cua_admin_van_con_khi_ban_khac_giu_khoa_va_chi_xoa_sau_khi_lam_xong()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (PaymentDbContext db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseNpgsql(tam.ChuoiKetNoi).Options))
                {
                    await db.Database.MigrateAsync();
                }

                DongHoGia dongHo = new DongHoGia();
                using (ServiceProvider sp = TaoDichVu(tam.ChuoiKetNoi))
                {
                    DoiSoatCongService banA = new DoiSoatCongService(
                        tam.ChuoiKetNoi, tam.ChuoiKetNoi, new SettingsStore(), dongHo, sp.GetRequiredService<IServiceScopeFactory>(),
                        NullLogger<DoiSoatCongService>.Instance);
                    DoiSoatCongService banB = new DoiSoatCongService(
                        tam.ChuoiKetNoi, tam.ChuoiKetNoi, new SettingsStore(), dongHo, sp.GetRequiredService<IServiceScopeFactory>(),
                        NullLogger<DoiSoatCongService>.Instance);

                    Assert.False(await banB.CoYeuCauLamLaiAsync(CancellationToken.None));

                    // Ban B dang doi soat (giu khoa job 3480011). Admin bam "lam lai ngay 04/12" toi ban A.
                    await using (KhoaTuVan? giu = await KhoaTuVan.ThuLayAsync(tam.ChuoiKetNoi, 3_480_011, CancellationToken.None))
                    {
                        Assert.NotNull(giu);
                        await banA.GhiYeuCauLamLaiAsync(new DateOnly(2026, 12, 4), CancellationToken.None);
                        await banA.GhiYeuCauLamLaiAsync(new DateOnly(2026, 12, 2), CancellationToken.None);
                    }

                    // Ban nao lay duoc khoa o vong sau cung thay du yeu cau, ngay cu nhat truoc.
                    List<YeuCauDoiSoatCong> ds = await banB.DocYeuCauLamLaiAsync(CancellationToken.None);
                    Assert.Equal(2, ds.Count);
                    Assert.Equal(new DateOnly(2026, 12, 2), ds[0].Day);
                    Assert.Equal(new DateOnly(2026, 12, 4), ds[1].Day);

                    // Admin bam lai ngay 04/12 luc ban B dang lam → yeu cau moi hon khong bi xoa theo ban da doc.
                    dongHo.BayGio = dongHo.BayGio.AddMinutes(2);
                    await banA.GhiYeuCauLamLaiAsync(new DateOnly(2026, 12, 4), CancellationToken.None);
                    foreach (YeuCauDoiSoatCong y in ds)
                    {
                        await banB.XoaYeuCauLamLaiAsync(y, CancellationToken.None);
                    }

                    List<YeuCauDoiSoatCong> con = await banA.DocYeuCauLamLaiAsync(CancellationToken.None);
                    Assert.Single(con);
                    Assert.Equal(new DateOnly(2026, 12, 4), con[0].Day);

                    await banA.XoaYeuCauLamLaiAsync(con[0], CancellationToken.None);
                    Assert.False(await banA.CoYeuCauLamLaiAsync(CancellationToken.None));
                }
            }
        }

        [PostgresFact]
        public async Task Hai_admin_bam_cung_mot_ngay_cung_luc_chi_con_mot_dong()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (PaymentDbContext db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseNpgsql(tam.ChuoiKetNoi).Options))
                {
                    await db.Database.MigrateAsync();
                }

                using (ServiceProvider sp = TaoDichVu(tam.ChuoiKetNoi))
                {
                    DoiSoatCongService s = new DoiSoatCongService(
                        tam.ChuoiKetNoi, tam.ChuoiKetNoi, new SettingsStore(), new DongHoGia(), sp.GetRequiredService<IServiceScopeFactory>(),
                        NullLogger<DoiSoatCongService>.Instance);
                    await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => s.GhiYeuCauLamLaiAsync(new DateOnly(2026, 12, 4), CancellationToken.None)));
                    Assert.Single(await s.DocYeuCauLamLaiAsync(CancellationToken.None));
                }
            }
        }
    }
}
