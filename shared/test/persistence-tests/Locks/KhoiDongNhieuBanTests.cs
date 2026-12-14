using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Crowd.BuildingBlocks.Persistence.Tests.Locks
{
    /// <summary>
    /// Nhieu ban len cung luc (kiem-nhieu-ban 5.5): buoc tao / dat mat khau role doc cheo duoi KhoaKhoiDong khong con
    /// "role already exists" / "tuple concurrently updated". Postgres THAT (can DATN_TEST_PG). Role la cua CA may chu nen test dung
    /// ten ngau nhien va xoa sau.
    /// </summary>
    public sealed class KhoiDongNhieuBanTests
    {
        private static DbContext TaoDb(string chuoi)
        {
            return new DbContext(new DbContextOptionsBuilder().UseNpgsql(chuoi).Options);
        }

        private static IConfiguration CauHinh(string role)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { { ReaderRoles.Section + ":" + role, "mat_khau_thu_" + Guid.NewGuid().ToString("N") } })
                .Build();
        }

        private static async Task XoaRoleAsync(string chuoi, string role)
        {
            await using (NpgsqlConnection c = new NpgsqlConnection(chuoi))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand("DROP ROLE IF EXISTS " + role, c))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }

        [PostgresFact]
        public async Task Sau_ban_cung_tao_va_dat_mat_khau_role_duoi_khoa_deu_thanh_cong()
        {
            string role = "r_" + Guid.NewGuid().ToString("N");
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                try
                {
                    IConfiguration cfg = CauHinh(role);
                    Task<int>[] ban = Enumerable.Range(0, 6).Select(async _ =>
                    {
                        using (DbContext db = TaoDb(tam.ChuoiKetNoi))
                        {
                            int so = 0;
                            await KhoaKhoiDong.ChayAsync(db, NullLogger.Instance, async () =>
                            {
                                so = await ReaderRoles.DamBaoDangNhapAsync(db, cfg, NullLogger.Instance, CancellationToken.None);
                            }, CancellationToken.None);
                            return so;
                        }
                    }).ToArray();

                    int[] kq = await Task.WhenAll(ban);
                    Assert.All(kq, so => Assert.Equal(1, so));
                }
                finally
                {
                    NpgsqlConnection.ClearAllPools();
                    await XoaRoleAsync(tam.ChuoiKetNoi, role);
                }
            }
        }
    }
}
