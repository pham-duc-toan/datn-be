using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.BuildingBlocks.Persistence.Locks
{
    /// <summary>
    /// Khoa tu van (advisory lock) cua Postgres cap PHIEN tren mot ket noi RIENG: nhieu ban cua cung mot service (K8s: moi
    /// service &gt;= 2 ban, cuon chieu, HPA) khong chay chong mot job / mot buoc khoi dong. Giu khoa tu luc lay toi luc
    /// <see cref="DisposeAsync"/>; pod chet thi ket noi dong va Postgres nha khoa (khong ket vinh vien).
    ///
    /// Hai cach lay:
    ///   - <see cref="ThuLayAsync"/>: khong lay duoc → tra null, ban goi BO vong do (job dinh ky: ban kia dang chay).
    ///   - <see cref="LayCoChoAsync"/>: cho toi khi lay duoc (buoc khoi dong: ban sau doi ban dau xong roi thay viec da lam).
    ///
    /// Khoa la so nguyen 64 bit THEO TUNG DATABASE; bang tra ma khoa nam o docs/kien-truc-backend.md (muc 3.77).
    /// </summary>
    public sealed class KhoaTuVan : IAsyncDisposable
    {
        private readonly NpgsqlConnection _ketNoi;
        private readonly long _khoa;
        private bool _daNha;

        private KhoaTuVan(NpgsqlConnection ketNoi, long khoa)
        {
            _ketNoi = ketNoi;
            _khoa = khoa;
        }

        public long Khoa
        {
            get { return _khoa; }
        }

        /// <summary>Thu lay khoa mot lan. null = ban khac dang giu.</summary>
        public static async Task<KhoaTuVan?> ThuLayAsync(string chuoiKetNoi, long khoa, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(chuoiKetNoi))
            {
                throw new ArgumentException("Thieu chuoi ket noi.", nameof(chuoiKetNoi));
            }

            NpgsqlConnection ketNoi = new NpgsqlConnection(chuoiKetNoi);
            try
            {
                await ketNoi.OpenAsync(ct);
                if (await ThuAsync(ketNoi, khoa, ct))
                {
                    return new KhoaTuVan(ketNoi, khoa);
                }
            }
            catch
            {
                await ketNoi.DisposeAsync();
                throw;
            }

            await ketNoi.DisposeAsync();
            return null;
        }

        /// <summary>
        /// Cho toi khi lay duoc khoa (thu lai moi <paramref name="nhip"/>), toi da <paramref name="choToiDa"/> — het han thi
        /// TimeoutException (pod khoi dong lai, khong ket vo han neu ban giu khoa treo).
        /// </summary>
        public static async Task<KhoaTuVan> LayCoChoAsync(
            string chuoiKetNoi, long khoa, TimeSpan choToiDa, TimeSpan nhip, ILogger? logger, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(chuoiKetNoi))
            {
                throw new ArgumentException("Thieu chuoi ket noi.", nameof(chuoiKetNoi));
            }

            NpgsqlConnection ketNoi = new NpgsqlConnection(chuoiKetNoi);
            try
            {
                await ketNoi.OpenAsync(ct);
                DateTimeOffset han = DateTimeOffset.UtcNow + choToiDa;
                bool daBao = false;
                while (true)
                {
                    if (await ThuAsync(ketNoi, khoa, ct))
                    {
                        return new KhoaTuVan(ketNoi, khoa);
                    }

                    if (DateTimeOffset.UtcNow >= han)
                    {
                        throw new TimeoutException(
                            "Cho khoa tu van " + khoa.ToString(CultureInfo.InvariantCulture) + " qua " + choToiDa.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " giay.");
                    }

                    if (!daBao && logger != null)
                    {
                        daBao = true;
                        logger.LogInformation("Khoa tu van {Khoa}: ban khac dang giu — cho", khoa);
                    }

                    await Task.Delay(nhip, ct);
                }
            }
            catch
            {
                await ketNoi.DisposeAsync();
                throw;
            }
        }

        private static async Task<bool> ThuAsync(NpgsqlConnection ketNoi, long khoa, CancellationToken ct)
        {
            await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", ketNoi))
            {
                cmd.Parameters.AddWithValue("k", khoa);
                object? v = await cmd.ExecuteScalarAsync(ct);
                return v is bool && (bool)v;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_daNha)
            {
                return;
            }

            _daNha = true;
            try
            {
                await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", _ketNoi))
                {
                    cmd.Parameters.AddWithValue("k", _khoa);
                    await cmd.ExecuteScalarAsync(CancellationToken.None);
                }
            }
            catch (NpgsqlException)
            {
                // Ket noi hong: dong ket noi cung tu nha khoa phien.
            }
            catch (InvalidOperationException)
            {
                // Ket noi da dong.
            }

            await _ketNoi.DisposeAsync();
        }
    }
}
