using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Payment.Api.Services
{
    /// <summary>Trang thai khoa cua mot tai khoan, doc tu view v_user_status cua identity.</summary>
    public sealed class TrangThaiKhoaTaiKhoan
    {
        public TrangThaiKhoaTaiKhoan(bool biKhoa, string? lyDo, DateTimeOffset? lucKhoa)
        {
            BiKhoa = biKhoa;
            LyDo = lyDo;
            LucKhoa = lucKhoa;
        }

        public bool BiKhoa { get; }

        public string? LyDo { get; }

        public DateTimeOffset? LucKhoa { get; }
    }

    /// <summary>
    /// Nguon trang thai khoa tai khoan nguoi dung. Tra null khi KHONG doc duoc (identity tat / chua cau hinh) — nguoi goi
    /// phai chay tiep, trang thai de trong; dung de man chi tien khong hong khi identity sap.
    /// </summary>
    public interface INguonTrangThaiNguoiDung
    {
        /// <summary>Trang thai cua cac nguoi dung (nguoi khong co trong view thi khong co trong ket qua). Null = khong doc duoc.</summary>
        Task<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?> LayAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

        /// <summary>Toi da <paramref name="toiDa"/> tai khoan dang bi khoa, moi khoa nhat truoc. Null = khong doc duoc.</summary>
        Task<IReadOnlyList<Guid>?> DanhSachBiKhoaAsync(int toiDa, CancellationToken ct);
    }

    /// <summary>
    /// Doc THANG view v_user_status cua identity_db (kien truc 3.32, role payment_reader chi SELECT duoc view nay) — khong
    /// co bang ban sao. Chi goi theo TRANG (IN theo user_id cua trang, khoa chinh) hoac lay danh sach bi khoa (chi muc mot
    /// phan ix_users_bi_khoa o identity). Loi ket noi / het gio → ghi Warning, tra null.
    /// </summary>
    public sealed class NguonTrangThaiNguoiDung : INguonTrangThaiNguoiDung, IDisposable
    {
        /// <summary>Cho toi da bao lau (ket noi + truy van) truoc khi bo qua cot trang thai.</summary>
        private static readonly TimeSpan ChoToiDa = TimeSpan.FromSeconds(3);

        private readonly NpgsqlDataSource? _identity;
        private readonly ILogger<NguonTrangThaiNguoiDung> _logger;

        /// <param name="identityRead">Chuoi ket noi role payment_reader toi identity_db; rong = chua cau hinh (moi lan doc tra null).</param>
        public NguonTrangThaiNguoiDung(string? identityRead, ILogger<NguonTrangThaiNguoiDung> logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
            if (string.IsNullOrWhiteSpace(identityRead))
            {
                _logger.LogWarning("Thieu ConnectionStrings:IdentityRead — man chi tien se khong hien trang thai khoa tai khoan nguoi rut.");
                _identity = null;
            }
            else
            {
                _identity = NpgsqlDataSource.Create(identityRead);
            }
        }

        public void Dispose()
        {
            if (_identity != null)
            {
                _identity.Dispose();
            }
        }

        public async Task<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?> LayAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
        {
            if (userIds == null)
            {
                throw new ArgumentNullException(nameof(userIds));
            }

            Dictionary<Guid, TrangThaiKhoaTaiKhoan> d = new Dictionary<Guid, TrangThaiKhoaTaiKhoan>();
            if (userIds.Count == 0)
            {
                return d;
            }

            if (_identity == null)
            {
                return null;
            }

            try
            {
                using (CancellationTokenSource het = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    het.CancelAfter(ChoToiDa);
                    await using (NpgsqlCommand cmd = _identity.CreateCommand(
                        "SELECT user_id, is_locked, lock_reason, locked_at FROM v_user_status WHERE user_id = ANY($1)"))
                    {
                        cmd.Parameters.Add(new NpgsqlParameter { Value = userIds.ToArray() });
                        await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(het.Token))
                        {
                            while (await r.ReadAsync(het.Token))
                            {
                                d[r.GetGuid(0)] = new TrangThaiKhoaTaiKhoan(
                                    r.GetBoolean(1),
                                    r.IsDBNull(2) ? null : r.GetString(2),
                                    r.IsDBNull(3) ? null : r.GetFieldValue<DateTimeOffset>(3));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (LaLoiDocKhongDuoc(ex, ct))
            {
                _logger.LogWarning(ex, "Khong doc duoc view v_user_status cua identity — bo trong trang thai khoa tai khoan.");
                return null;
            }

            return d;
        }

        public async Task<IReadOnlyList<Guid>?> DanhSachBiKhoaAsync(int toiDa, CancellationToken ct)
        {
            if (_identity == null)
            {
                return null;
            }

            List<Guid> ds = new List<Guid>();
            try
            {
                using (CancellationTokenSource het = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    het.CancelAfter(ChoToiDa);
                    // locked_at IS NOT NULL khop dung chi muc mot phan ix_users_bi_khoa; moi khoa nhat truoc.
                    await using (NpgsqlCommand cmd = _identity.CreateCommand(
                        "SELECT user_id FROM v_user_status WHERE locked_at IS NOT NULL ORDER BY locked_at DESC LIMIT $1"))
                    {
                        cmd.Parameters.Add(new NpgsqlParameter { Value = toiDa });
                        await using (NpgsqlDataReader r = await cmd.ExecuteReaderAsync(het.Token))
                        {
                            while (await r.ReadAsync(het.Token))
                            {
                                ds.Add(r.GetGuid(0));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (LaLoiDocKhongDuoc(ex, ct))
            {
                _logger.LogWarning(ex, "Khong doc duoc danh sach tai khoan bi khoa tu view v_user_status cua identity.");
                return null;
            }

            return ds;
        }

        /// <summary>Loi ket noi / het gio / quyen (khong phai do nguoi goi huy request).</summary>
        private static bool LaLoiDocKhongDuoc(Exception ex, CancellationToken ct)
        {
            if (ct.IsCancellationRequested)
            {
                return false;
            }

            return ex is NpgsqlException || ex is TimeoutException || ex is OperationCanceledException || ex is IOException
                   || ex is InvalidOperationException;
        }
    }
}
