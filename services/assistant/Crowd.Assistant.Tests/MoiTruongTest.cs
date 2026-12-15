using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Persistence;
using Crowd.Assistant.Api.Services;
using Crowd.BuildingBlocks.Settings;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Crowd.Assistant.Tests
{
    /// <summary>Dong ho gia: test chinh gio (het han giu luot, qua ngay).</summary>
    internal sealed class DongHoGia : TimeProvider
    {
        public DateTimeOffset BayGio { get; set; } = new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            return BayGio;
        }

        public void Tang(TimeSpan khoang)
        {
            BayGio = BayGio + khoang;
        }
    }

    /// <summary>Model gia: test dat hanh vi tung lan goi (tra ngay, treo cho tin hieu, nem loi).</summary>
    internal sealed class TraLoiGia : ITraLoi
    {
        private int _soLanGoi;

        public Func<int, YeuCauTraLoi, CancellationToken, Task<KetQuaTraLoi>> XuLy { get; set; } =
            (lan, yc, ct) => Task.FromResult(new KetQuaTraLoi { Text = "tra loi " + lan });

        /// <summary>So lan model bi goi.</summary>
        public int SoLanGoi
        {
            get { return Volatile.Read(ref _soLanGoi); }
        }

        public Task<KetQuaTraLoi> TraLoiAsync(YeuCauTraLoi yeuCau, CancellationToken ct)
        {
            int lan = Interlocked.Increment(ref _soLanGoi);
            return XuLy(lan, yeuCau, ct);
        }
    }

    /// <summary>
    /// Moi test mot database Postgres tam (can DATN_TEST_PG): migration that (bang messages chia phan vung) + phan vung hom nay → +3.
    /// </summary>
    internal sealed class MoiTruongTest : IAsyncDisposable
    {
        public DbTam Db { get; private set; } = null!;

        public ServiceProvider Sp { get; private set; } = null!;

        public DongHoGia DongHo { get; } = new DongHoGia();

        public TraLoiGia TraLoi { get; } = new TraLoiGia();

        public SettingsStore Settings { get; } = new SettingsStore();

        public Guid NguoiA { get; } = new Guid("a0000000-0000-0000-0000-000000000001");

        public Guid NguoiB { get; } = new Guid("b0000000-0000-0000-0000-000000000002");

        public static async Task<MoiTruongTest> TaoAsync()
        {
            MoiTruongTest m = new MoiTruongTest();
            m.Db = await PostgresTest.TaoDbAsync();

            ServiceCollection dv = new ServiceCollection();
            dv.AddDbContext<AssistantDbContext>(o => o.UseNpgsql(m.Db.ChuoiKetNoi));
            dv.AddSingleton<TimeProvider>(m.DongHo);
            dv.AddSingleton<ITraLoi>(m.TraLoi);
            dv.AddSingleton<ISettings>(m.Settings);
            dv.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
            dv.AddSingleton<QuanLyPhanVung>();
            dv.AddScoped<HoiThoaiService>();
            m.Sp = dv.BuildServiceProvider();

            using (IServiceScope scope = m.Sp.CreateScope())
            {
                AssistantDbContext db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();
                await db.Database.MigrateAsync();
                await m.Sp.GetRequiredService<QuanLyPhanVung>().TaoTruocAsync(db, CancellationToken.None);
            }

            return m;
        }

        /// <summary>Chay mot viec voi dich vu trong scope RIENG (moi request that la mot scope / mot DbContext).</summary>
        public async Task<T> ChayAsync<T>(Func<HoiThoaiService, Task<T>> viec)
        {
            using (IServiceScope scope = Sp.CreateScope())
            {
                return await viec(scope.ServiceProvider.GetRequiredService<HoiThoaiService>());
            }
        }

        public async Task ChayAsync(Func<HoiThoaiService, Task> viec)
        {
            using (IServiceScope scope = Sp.CreateScope())
            {
                await viec(scope.ServiceProvider.GetRequiredService<HoiThoaiService>());
            }
        }

        public async Task<Guid> TaoCuocAsync(Guid nguoi, string vai)
        {
            CuocTroChuyenDto c = await ChayAsync(s => s.TaoCuocAsync(nguoi, vai, CancellationToken.None));
            return c.Id;
        }

        public Task<CapHoiDapDto> GuiAsync(Guid nguoi, Guid cuoc, Guid clientId, string text, string page = "/vi")
        {
            return ChayAsync(s => s.GuiTinAsync(
                nguoi, "labeler", "Bearer x", cuoc,
                new GuiTinRequest { ClientMessageId = clientId, Text = text, Page = page },
                CancellationToken.None));
        }

        public async Task<object?> ScalarAsync(string sql)
        {
            await using (NpgsqlConnection c = new NpgsqlConnection(Db.ChuoiKetNoi))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand(sql, c))
                {
                    return await cmd.ExecuteScalarAsync();
                }
            }
        }

        public async Task<long> DemAsync(string sql)
        {
            object? kq = await ScalarAsync(sql);
            return Convert.ToInt64(kq, System.Globalization.CultureInfo.InvariantCulture);
        }

        public async Task LenhAsync(string sql)
        {
            await ScalarAsync(sql);
        }

        public async Task<List<string>> DanhSachAsync(string sql)
        {
            List<string> ds = new List<string>();
            await using (NpgsqlConnection c = new NpgsqlConnection(Db.ChuoiKetNoi))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand(sql, c))
                {
                    await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync())
                    {
                        while (await r.ReadAsync())
                        {
                            ds.Add(r.GetString(0));
                        }
                    }
                }
            }

            return ds;
        }

        public async ValueTask DisposeAsync()
        {
            await Sp.DisposeAsync();
            await Db.DisposeAsync();
        }
    }
}
