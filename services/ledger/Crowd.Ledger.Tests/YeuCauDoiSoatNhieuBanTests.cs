using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Ledger.Api.Services;
using Crowd.Ledger.Domain.DoiSoat;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Crowd.Ledger.Infrastructure.Persistence;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Crowd.Ledger.Tests
{
    /// <summary>
    /// "Doi chieu toan bo" cua admin khi chay NHIEU BAN ledger (kiem-nhieu-ban 5.11) tren Postgres THAT (can DATN_TEST_PG):
    /// yeu cau luu ben, khong mat khi ban khac giu khoa job; xong moi xoa; yeu cau bam them luc dang chay duoc giu.
    /// </summary>
    public sealed class YeuCauDoiSoatNhieuBanTests
    {
        private sealed class DongHoGia : TimeProvider
        {
            public DateTimeOffset BayGio { get; set; } = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow()
            {
                return BayGio;
            }
        }

        private static (DoiSoatSoCaiService Service, ServiceProvider Sp) TaoBan(string chuoi, DongHoGia dongHo)
        {
            ServiceCollection dv = new ServiceCollection();
            dv.AddDbContext<LedgerDbContext>(o => o.UseNpgsql(chuoi));
            ServiceProvider sp = dv.BuildServiceProvider();
            DoiSoatSoCaiService s = new DoiSoatSoCaiService(
                chuoi,
                new SoCaiClickStore("Host=khong-ket-noi;Port=8123"),
                new SettingsStore(),
                dongHo,
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<DoiSoatSoCaiService>.Instance);
            return (s, sp);
        }

        [PostgresFact]
        public async Task Yeu_cau_cua_admin_van_con_khi_ban_khac_dang_giu_khoa_job_va_chi_xoa_sau_khi_lam_xong()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                DongHoGia dongHo = new DongHoGia();
                using (LedgerDbContext db = new LedgerDbContext(new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(tam.ChuoiKetNoi).Options))
                {
                    await db.Database.MigrateAsync();
                }

                (DoiSoatSoCaiService banA, ServiceProvider spA) = TaoBan(tam.ChuoiKetNoi, dongHo);
                (DoiSoatSoCaiService banB, ServiceProvider spB) = TaoBan(tam.ChuoiKetNoi, dongHo);
                using (spA)
                using (spB)
                {
                    Assert.False(await banB.CoYeuCauToanBoAsync(CancellationToken.None));

                    // Ban B dang doi soat (giu khoa job 3480002). Admin bam "doi chieu toan bo" toi ban A: A khong lay duoc khoa nhung
                    // yeu cau da duoc luu BEN.
                    await using (KhoaTuVan? giu = await KhoaTuVan.ThuLayAsync(tam.ChuoiKetNoi, 3_480_002, CancellationToken.None))
                    {
                        Assert.NotNull(giu);
                        Assert.Null(await KhoaTuVan.ThuLayAsync(tam.ChuoiKetNoi, 3_480_002, CancellationToken.None));
                        await banA.GhiYeuCauToanBoAsync(CancellationToken.None);
                    }

                    // B xong, A (hoac bat ky ban nao) lay duoc khoa o vong sau: thay yeu cau, du A / B la ai.
                    DateTimeOffset? daDoc = await banB.DocYeuCauToanBoAsync(CancellationToken.None);
                    Assert.Equal(dongHo.BayGio, daDoc);
                    Assert.True(await banA.CoYeuCauToanBoAsync(CancellationToken.None));

                    // Trong luc dang doi chieu admin bam them → yeu cau moi hon, KHONG bi xoa theo yeu cau cu.
                    dongHo.BayGio = dongHo.BayGio.AddMinutes(3);
                    await banA.GhiYeuCauToanBoAsync(CancellationToken.None);
                    await banB.XoaYeuCauToanBoAsync(daDoc!.Value, CancellationToken.None);
                    Assert.True(await banA.CoYeuCauToanBoAsync(CancellationToken.None));

                    // Lam xong yeu cau moi → xoa het.
                    DateTimeOffset? moi = await banA.DocYeuCauToanBoAsync(CancellationToken.None);
                    await banA.XoaYeuCauToanBoAsync(moi!.Value, CancellationToken.None);
                    Assert.False(await banB.CoYeuCauToanBoAsync(CancellationToken.None));
                }
            }
        }

        [PostgresFact]
        public async Task Hai_admin_bam_cung_luc_chi_con_mot_dong_yeu_cau()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                DongHoGia dongHo = new DongHoGia();
                using (LedgerDbContext db = new LedgerDbContext(new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(tam.ChuoiKetNoi).Options))
                {
                    await db.Database.MigrateAsync();
                }

                (DoiSoatSoCaiService banA, ServiceProvider spA) = TaoBan(tam.ChuoiKetNoi, dongHo);
                (DoiSoatSoCaiService banB, ServiceProvider spB) = TaoBan(tam.ChuoiKetNoi, dongHo);
                using (spA)
                using (spB)
                {
                    await Task.WhenAll(
                        banA.GhiYeuCauToanBoAsync(CancellationToken.None),
                        banB.GhiYeuCauToanBoAsync(CancellationToken.None),
                        banA.GhiYeuCauToanBoAsync(CancellationToken.None),
                        banB.GhiYeuCauToanBoAsync(CancellationToken.None));

                    using (LedgerDbContext db = new LedgerDbContext(new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(tam.ChuoiKetNoi).Options))
                    {
                        Assert.Equal(1, await db.YeuCauDoiSoats.CountAsync());
                    }
                }
            }
        }
    }
}
