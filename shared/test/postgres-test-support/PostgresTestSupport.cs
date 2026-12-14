using System;
using System.Threading.Tasks;
using Npgsql;
using Xunit;

namespace Crowd.Testing
{
    /// <summary>
    /// Test can Postgres THAT (khoa tu van, SKIP LOCKED, migration chay dong thoi). Chi chay khi dat bien moi truong
    /// DATN_TEST_PG = chuoi ket noi toi mot may chu Postgres CHO PHEP tao database (vd
    /// "Host=127.0.0.1;Port=55432;Username=postgres;Password=test"); khong dat thi test bi bo qua — `dotnet test` van xanh.
    /// Moi test tao mot database rieng (ten ngau nhien) roi xoa — khong dung database cua stack demo.
    /// File nay duoc project test nao can thi nap bang &lt;Compile Include Link&gt;.
    /// </summary>
    public sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(PostgresTest.MayChu))
            {
                Skip = "Bo qua: dat DATN_TEST_PG (chuoi ket noi Postgres tam) de chay test can Postgres that.";
            }
        }
    }

    /// <summary>Nhu PostgresFact, cho test can Redis that: dat DATN_TEST_REDIS (vd "127.0.0.1:56379") tro toi mot Redis tam.</summary>
    public sealed class RedisFactAttribute : FactAttribute
    {
        public RedisFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(RedisTest.MayChu))
            {
                Skip = "Bo qua: dat DATN_TEST_REDIS (dia chi Redis tam) de chay test can Redis that.";
            }
        }
    }

    public static class RedisTest
    {
        public static string? MayChu
        {
            get { return Environment.GetEnvironmentVariable("DATN_TEST_REDIS"); }
        }
    }

    public static class PostgresTest
    {
        public static string? MayChu
        {
            get { return Environment.GetEnvironmentVariable("DATN_TEST_PG"); }
        }

        /// <summary>Tao database tam; Dispose xoa (WITH FORCE).</summary>
        public static async Task<DbTam> TaoDbAsync()
        {
            string may = MayChu ?? throw new InvalidOperationException("Thieu DATN_TEST_PG.");
            string ten = "t_" + Guid.NewGuid().ToString("N");
            await using (NpgsqlConnection c = new NpgsqlConnection(may))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand("CREATE DATABASE " + ten, c))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }

            NpgsqlConnectionStringBuilder b = new NpgsqlConnectionStringBuilder(may);
            b.Database = ten;
            return new DbTam(may, ten, b.ConnectionString);
        }
    }

    public sealed class DbTam : IAsyncDisposable
    {
        private readonly string _may;
        private readonly string _ten;

        public DbTam(string may, string ten, string chuoiKetNoi)
        {
            _may = may;
            _ten = ten;
            ChuoiKetNoi = chuoiKetNoi;
        }

        public string ChuoiKetNoi { get; }

        public async ValueTask DisposeAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using (NpgsqlConnection c = new NpgsqlConnection(_may))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand("DROP DATABASE IF EXISTS " + _ten + " WITH (FORCE)", c))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }
    }
}
