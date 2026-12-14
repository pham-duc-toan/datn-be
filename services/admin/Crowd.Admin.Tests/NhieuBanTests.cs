using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Persistence;
using Crowd.Admin.Api.Services;
using Crowd.Admin.Api.Workers;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Settings;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Crowd.Admin.Tests
{
    /// <summary>
    /// Admin chay NHIEU BAN (kiem-nhieu-ban 5.1, 5.6, 5.9) tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua):
    /// ban cu khong xoa khoa / gia tri cua ban moi, hai ban khoi dong cung luc khong loi, moi ban thay gia tri moi sau vong nap lai,
    /// canh bao DLQ chi mot email du co bao nhieu ban.
    /// </summary>
    public sealed class NhieuBanTests
    {
        private sealed class DongHoGia : TimeProvider
        {
            private DateTimeOffset _bayGio = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

            public void Tien(TimeSpan khoang)
            {
                _bayGio = _bayGio + khoang;
            }

            public override DateTimeOffset GetUtcNow()
            {
                return _bayGio;
            }
        }

        private static AdminDbContext TaoDb(string chuoi)
        {
            return new AdminDbContext(new DbContextOptionsBuilder<AdminDbContext>().UseNpgsql(chuoi).Options);
        }

        private static SettingService TaoService(AdminDbContext db, SettingsStore store)
        {
            return new SettingService(db, new OutboxWriter(db), store, TimeProvider.System, NullLogger<SettingService>.Instance);
        }

        private static Dictionary<string, System.Text.Json.Nodes.JsonNode> KhongDev()
        {
            return new Dictionary<string, System.Text.Json.Nodes.JsonNode>();
        }

        [PostgresFact]
        public async Task Ban_cu_khoi_dong_lai_khong_xoa_khoa_cua_ban_moi_va_khong_dat_lai_gia_tri_admin()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    await db.Database.MigrateAsync();
                    SettingService s = TaoService(db, new SettingsStore());
                    await s.KhoiTaoAsync(KhongDev(), CancellationToken.None);

                    // Ban MOI da them khoa "fee.future_rule" (khong co trong danh muc cua ban cu), admin dat 12; va admin doi phi nen tang 30 → 12.
                    await db.Database.ExecuteSqlRawAsync(
                        "INSERT INTO settings (key, value, version, updated_at) VALUES ('fee.future_rule', '12', 5, now())");
                    await s.DoiAsync(
                        SettingKeys.FeePlatformPercent,
                        new UpdateSettingRequest { Value = JsonDocument.Parse("12").RootElement },
                        Guid.NewGuid(),
                        CancellationToken.None);
                }

                // Ban CU khoi dong lai (rollback / HPA nhan ban tu ReplicaSet cu).
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    SettingsStore store = new SettingsStore();
                    int moi = await TaoService(db, store).KhoiTaoAsync(KhongDev(), CancellationToken.None);
                    Assert.Equal(0, moi);

                    Setting? tuongLai = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == "fee.future_rule");
                    Assert.NotNull(tuongLai);
                    Assert.Equal("12", tuongLai!.ValueJson);
                    Assert.Equal(5, tuongLai.Version);

                    Setting phi = await db.Settings.AsNoTracking().FirstAsync(x => x.Key == SettingKeys.FeePlatformPercent);
                    Assert.Equal("12", phi.ValueJson);
                    Assert.Equal(12, store.SoNguyen(SettingKeys.FeePlatformPercent));
                }
            }
        }

        [PostgresFact]
        public async Task Bon_ban_khoi_dong_cung_luc_khong_loi_va_moi_khoa_chi_co_mot_dong()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    await db.Database.MigrateAsync();
                }

                // KHONG dung khoa khoi dong: lop bao ve cuoi la chinh KhoiTaoAsync (thu lai khi vi pham khoa chinh).
                int[] soMoi = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
                {
                    using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                    {
                        return await TaoService(db, new SettingsStore()).KhoiTaoAsync(KhongDev(), CancellationToken.None);
                    }
                }));

                Assert.Equal(SettingCatalog.TatCa.Count, soMoi.Sum());
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    Assert.Equal(SettingCatalog.TatCa.Count, await db.Settings.CountAsync());
                    Assert.Equal(SettingCatalog.TatCa.Count, await db.SettingHistory.CountAsync());
                }
            }
        }

        [PostgresFact]
        public async Task Moi_ban_admin_thay_gia_tri_moi_sau_vong_nap_lai()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                SettingsStore storeA = new SettingsStore();
                SettingsStore storeB = new SettingsStore();
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    await db.Database.MigrateAsync();
                    await TaoService(db, storeA).KhoiTaoAsync(KhongDev(), CancellationToken.None);
                }

                ServiceCollection dv = new ServiceCollection();
                dv.AddDbContext<AdminDbContext>(o => o.UseNpgsql(tam.ChuoiKetNoi));
                dv.AddScoped<IOutboxWriter>(sp => new OutboxWriter(sp.GetRequiredService<AdminDbContext>()));
                dv.AddSingleton(storeB);
                dv.AddSingleton(TimeProvider.System);
                dv.AddLogging();
                dv.AddScoped<SettingService>(sp => new SettingService(
                    sp.GetRequiredService<AdminDbContext>(), sp.GetRequiredService<IOutboxWriter>(), storeB, TimeProvider.System,
                    NullLogger<SettingService>.Instance));
                using (ServiceProvider sp = dv.BuildServiceProvider())
                {
                    // Ban B khoi dong: nap bo nho (gia tri mac dinh 5 giay).
                    await new SettingNapLaiWorker(sp.GetRequiredService<IServiceScopeFactory>(), storeB, NullLogger<SettingNapLaiWorker>.Instance)
                        .NapMotLanAsync(CancellationToken.None);
                    Assert.Equal(30, storeB.SoNguyen(SettingKeys.FeePlatformPercent));

                    // Admin doi qua ban A (PUT toi ban A): chi store cua A duoc cap nhat luc doi.
                    using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                    {
                        await TaoService(db, storeA).DoiAsync(
                            SettingKeys.FeePlatformPercent,
                            new UpdateSettingRequest { Value = JsonDocument.Parse("20").RootElement },
                            Guid.NewGuid(),
                            CancellationToken.None);
                    }

                    Assert.Equal(20, storeA.SoNguyen(SettingKeys.FeePlatformPercent));
                    Assert.Equal(30, storeB.SoNguyen(SettingKeys.FeePlatformPercent));

                    // Vong nap lai cua ban B → thay gia tri moi.
                    await new SettingNapLaiWorker(sp.GetRequiredService<IServiceScopeFactory>(), storeB, NullLogger<SettingNapLaiWorker>.Instance)
                        .NapMotLanAsync(CancellationToken.None);
                    Assert.Equal(20, storeB.SoNguyen(SettingKeys.FeePlatformPercent));
                }
            }
        }

        private static (DlqMonitorWorker Worker, ServiceProvider Sp) TaoWorkerDlq(string chuoi, DongHoGia dongHo)
        {
            ServiceCollection dv = new ServiceCollection();
            dv.AddDbContext<AdminDbContext>(o => o.UseNpgsql(chuoi));
            dv.AddScoped<IOutboxWriter>(sp => new OutboxWriter(sp.GetRequiredService<AdminDbContext>()));
            ServiceProvider sp = dv.BuildServiceProvider();
            IConfiguration cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
            DlqMonitorWorker w = new DlqMonitorWorker(
                sp.GetRequiredService<IServiceScopeFactory>(),
                new HttpClientFactoryGia(),
                Options.Create(new RabbitMqOptions()),
                cfg,
                new SettingsStore(),
                dongHo,
                NullLogger<DlqMonitorWorker>.Instance);
            return (w, sp);
        }

        private sealed class HttpClientFactoryGia : IHttpClientFactory
        {
            public HttpClient CreateClient(string name)
            {
                return new HttpClient();
            }
        }

        private static async Task<int> SoEmailDlqAsync(string chuoi)
        {
            using (AdminDbContext db = TaoDb(chuoi))
            {
                return await db.Outbox.CountAsync(x => x.EventType.Contains("ops.dlq_alert"));
            }
        }

        private static List<KeyValuePair<string, long>> BaMessage()
        {
            return new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("ledger-svc.deposit-confirmed.dlq", 3) };
        }

        [PostgresFact]
        public async Task Hai_ban_admin_cung_kiem_tra_dlq_chi_mot_ban_gui_email()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                using (AdminDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    await db.Database.MigrateAsync();
                }

                DongHoGia dongHo = new DongHoGia();
                (DlqMonitorWorker a, ServiceProvider spA) = TaoWorkerDlq(tam.ChuoiKetNoi, dongHo);
                (DlqMonitorWorker b, ServiceProvider spB) = TaoWorkerDlq(tam.ChuoiKetNoi, dongHo);
                using (spA)
                using (spB)
                {
                    // Hai ban cung toi mot luc: ban A giu khoa lau (doc RabbitMQ cham) → ban B bo vong, khong hoi RabbitMQ, khong bao.
                    TaskCompletionSource<bool> aDangGiu = new TaskCompletionSource<bool>();
                    TaskCompletionSource<bool> choA = new TaskCompletionSource<bool>();
                    Task<bool> vongA = a.ChayVongAsync(async () =>
                    {
                        aDangGiu.SetResult(true);
                        await choA.Task;
                        return BaMessage();
                    }, CancellationToken.None);
                    await aDangGiu.Task;

                    bool bGoiRabbit = false;
                    bool bChay = await b.ChayVongAsync(() =>
                    {
                        bGoiRabbit = true;
                        return Task.FromResult(BaMessage());
                    }, CancellationToken.None);
                    Assert.False(bChay);
                    Assert.False(bGoiRabbit);

                    choA.SetResult(true);
                    Assert.True(await vongA);
                    Assert.Equal(1, await SoEmailDlqAsync(tam.ChuoiKetNoi));

                    // Vong sau do ban B (hoac pod moi sau cuon chieu, bo nho trong) lay khoa: da bao roi, chua toi han nhac → KHONG bao lai.
                    Assert.True(await b.ChayVongAsync(() => Task.FromResult(BaMessage()), CancellationToken.None));
                    Assert.Equal(1, await SoEmailDlqAsync(tam.ChuoiKetNoi));

                    // Qua han nhac lai (mac dinh 3600 giay) van chua xu ly → nhac mot lan nua.
                    dongHo.Tien(TimeSpan.FromSeconds(3601));
                    Assert.True(await b.ChayVongAsync(() => Task.FromResult(BaMessage()), CancellationToken.None));
                    Assert.Equal(2, await SoEmailDlqAsync(tam.ChuoiKetNoi));

                    // DLQ ve 0 → quen trang thai; tai dien thi bao lai ngay.
                    Assert.True(await a.ChayVongAsync(
                        () => Task.FromResult(new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("ledger-svc.deposit-confirmed.dlq", 0) }),
                        CancellationToken.None));
                    Assert.True(await a.ChayVongAsync(() => Task.FromResult(BaMessage()), CancellationToken.None));
                    Assert.Equal(3, await SoEmailDlqAsync(tam.ChuoiKetNoi));
                }
            }
        }

        [Fact]
        public void Quyet_dinh_bao_dlq_theo_nguong_va_han_nhac_lai()
        {
            DateTimeOffset bayGio = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
            List<KeyValuePair<string, long>> dlq = new List<KeyValuePair<string, long>>
            {
                new KeyValuePair<string, long>("a.dlq", 3),
                new KeyValuePair<string, long>("b.dlq", 0),
                new KeyValuePair<string, long>("c.dlq", 5),
            };
            Dictionary<string, DateTimeOffset> daBao = new Dictionary<string, DateTimeOffset>
            {
                { "a.dlq", bayGio.AddMinutes(-10) },
                { "b.dlq", bayGio.AddMinutes(-10) },
                { "da-xoa.dlq", bayGio.AddMinutes(-10) },
            };

            DlqMonitorWorker.QuyetDinhBao qd = DlqMonitorWorker.QuyetDinh(dlq, daBao, bayGio, 1, TimeSpan.FromHours(1));

            // a: da bao 10 phut truoc, chua toi han nhac → khong bao. c: chua bao → bao. b (ve 0) va da-xoa (khong con) → quen.
            Assert.Single(qd.CanBao);
            Assert.Equal("c.dlq", qd.CanBao[0].Key);
            Assert.Equal(2, qd.CanQuen.Count);
            Assert.Contains("b.dlq", qd.CanQuen);
            Assert.Contains("da-xoa.dlq", qd.CanQuen);
        }
    }
}
