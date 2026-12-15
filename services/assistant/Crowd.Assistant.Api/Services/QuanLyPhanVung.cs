using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.Persistence;
using Crowd.BuildingBlocks.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>Ket qua mot luot don: bao nhieu phan vung tao / bo, bao nhieu cuoc tro chuyen het han bi xoa.</summary>
    public sealed class KetQuaDonPhanVung
    {
        public int PhanVungTao { get; init; }

        public int PhanVungBo { get; init; }

        public int CuocXoa { get; init; }
    }

    /// <summary>
    /// Phan vung theo ngay cua bang messages (ke hoach chatbot 3.4). Xoa lich su cu = BO NGUYEN phan vung qua han, khong
    /// xoa tung dong. Ten phan vung lay tu danh sach con THAT (pg_inherits) va chi dung toi ten dung mau messages_pYYYYMMDD.
    /// Khong co phan vung DEFAULT: tin roi vao do se khong bao gio duoc don, nen luon tao san hom nay → +3 ngay.
    /// </summary>
    public sealed class QuanLyPhanVung
    {
        /// <summary>Khoa tu van cua luot don (khac KhoaKhoiDong.Ma): nhieu ban chi mot ban lam, ban khac bo luot.</summary>
        public const long KhoaTuVanPhanVung = 3_900_113;

        /// <summary>So cuoc tro chuyen het han xoa moi lan (moi lo mot transaction).</summary>
        public const int LoXoaCuoc = 1000;

        private const string CauLietKeCon =
            "SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid WHERE i.inhparent = 'messages'::regclass";

        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<QuanLyPhanVung> _logger;

        public QuanLyPhanVung(ISettings settings, TimeProvider clock, ILogger<QuanLyPhanVung> logger)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        /// <summary>
        /// Tao phan vung hom nay → +3 ngay (UTC). Dung luc khoi dong, truoc khi mo cong HTTP, trong khoa khoi dong cua service
        /// (khong can khoa rieng): tin ghi vao ngay chua co phan vung se loi. Chay lai khong loi.
        /// </summary>
        /// <returns>So phan vung moi tao.</returns>
        public async Task<int> TaoTruocAsync(AssistantDbContext db, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            await using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
            {
                int tao = await TaoThieuAsync(db, tx, ct);
                await tx.CommitAsync(ct);
                return tao;
            }
        }

        /// <summary>
        /// Mot luot don dinh ky: tao truoc, bo phan vung qua han, xoa cuoc tro chuyen het han. Luot tao / bo nam trong mot
        /// transaction co pg_try_advisory_xact_lock; moi lo xoa cuoc la mot transaction rieng, cung lay khoa do.
        /// </summary>
        /// <returns>null = ban khac dang don, bo luot.</returns>
        public async Task<KetQuaDonPhanVung?> ChayLuotAsync(AssistantDbContext db, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            DateOnly homNay = PhanVungTinNhan.HomNayUtc(_clock.GetUtcNow());
            int soNgayGiu = _settings.SoNguyen(SettingKeys.AssistantRetentionDays);
            int tao;
            int bo;

            await using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
            {
                if (!await LayKhoaAsync(db, tx, ct))
                {
                    return null;
                }

                tao = await TaoThieuAsync(db, tx, ct);
                bo = await BoQuaHanAsync(db, tx, homNay, soNgayGiu, ct);
                await tx.CommitAsync(ct);
            }

            AssistantMetrics.GhiPhanVungBo(bo);

            DateTimeOffset moc = PhanVungTinNhan.MocGiuGio(homNay, soNgayGiu);
            int cuoc = 0;
            int lan;
            do
            {
                lan = 0;
                await using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
                {
                    if (!await LayKhoaAsync(db, tx, ct))
                    {
                        break;
                    }

                    await using (NpgsqlCommand cmd = Lenh(db, tx, @"
                        DELETE FROM conversations WHERE id IN (
                            SELECT id FROM conversations WHERE last_message_at < @moc
                            LIMIT @lo FOR UPDATE SKIP LOCKED)"))
                    {
                        cmd.Parameters.AddWithValue("moc", moc);
                        cmd.Parameters.AddWithValue("lo", LoXoaCuoc);
                        lan = await cmd.ExecuteNonQueryAsync(ct);
                    }

                    await tx.CommitAsync(ct);
                }

                cuoc += lan;
            }
            while (lan == LoXoaCuoc);

            return new KetQuaDonPhanVung { PhanVungTao = tao, PhanVungBo = bo, CuocXoa = cuoc };
        }

        private static async Task<bool> LayKhoaAsync(AssistantDbContext db, IDbContextTransaction tx, CancellationToken ct)
        {
            // Cho khoa bang cua bang cha toi da 5 giay: DROP phan vung can khoa bang cha trong tich tac, khong de hang doi
            // sau mot truy van dai lam dung moi lan ghi tin. Qua han thi luot loi, luot sau don tiep.
            await using (NpgsqlCommand dat = Lenh(db, tx, "SET LOCAL lock_timeout = '5s'"))
            {
                await dat.ExecuteNonQueryAsync(ct);
            }

            await using (NpgsqlCommand khoa = Lenh(db, tx, "SELECT pg_try_advisory_xact_lock(@khoa)"))
            {
                khoa.Parameters.AddWithValue("khoa", KhoaTuVanPhanVung);
                object? duoc = await khoa.ExecuteScalarAsync(ct);
                return duoc is bool && (bool)duoc;
            }
        }

        private static async Task<HashSet<string>> LietKeConAsync(AssistantDbContext db, IDbContextTransaction tx, CancellationToken ct)
        {
            HashSet<string> ten = new HashSet<string>(StringComparer.Ordinal);
            await using (NpgsqlCommand cmd = Lenh(db, tx, CauLietKeCon))
            {
                await using (NpgsqlDataReader doc = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await doc.ReadAsync(ct))
                    {
                        ten.Add(doc.GetString(0));
                    }
                }
            }

            return ten;
        }

        private async Task<int> TaoThieuAsync(AssistantDbContext db, IDbContextTransaction tx, CancellationToken ct)
        {
            DateOnly homNay = PhanVungTinNhan.HomNayUtc(_clock.GetUtcNow());
            HashSet<string> daCo = await LietKeConAsync(db, tx, ct);
            int tao = 0;
            foreach (DateOnly ngay in PhanVungTinNhan.NgayCanCo(homNay))
            {
                string ten = PhanVungTinNhan.Ten(ngay);
                if (daCo.Contains(ten))
                {
                    continue;
                }

                try
                {
                    // Ten + moc ngay sinh tu DateOnly (khong tu du lieu nguoi dung), DDL khong nhan tham so.
#pragma warning disable CA2100
                    await using (NpgsqlCommand cmd = Lenh(db, tx, "CREATE TABLE IF NOT EXISTS " + ten + " PARTITION OF " + PhanVungTinNhan.BangCha
                        + " FOR VALUES FROM ('" + MocSql(ngay) + "') TO ('" + MocSql(ngay.AddDays(1)) + "')"))
#pragma warning restore CA2100
                    {
                        await cmd.ExecuteNonQueryAsync(ct);
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // Ghi tin vao ngay chua co phan vung se loi → phai thay ngay.
                    _logger.LogError(ex, "Tao phan vung {Ten} cua bang messages that bai — tin ghi vao ngay nay se loi", ten);
                    throw;
                }

                tao++;
            }

            AssistantMetrics.GhiPhanVungTao(tao);
            if (tao > 0)
            {
                _logger.LogInformation("Tro ly: tao {So} phan vung messages (toi {Den})", tao, PhanVungTinNhan.Ten(homNay.AddDays(PhanVungTinNhan.SoNgayTaoTruoc)));
            }

            return tao;
        }

        private async Task<int> BoQuaHanAsync(AssistantDbContext db, IDbContextTransaction tx, DateOnly homNay, int soNgayGiu, CancellationToken ct)
        {
            DateOnly moc = PhanVungTinNhan.MocGiu(homNay, soNgayGiu);
            HashSet<string> con = await LietKeConAsync(db, tx, ct);
            int bo = 0;
            foreach (string ten in con)
            {
                DateOnly ngay;
                if (!PhanVungTinNhan.TryDocNgay(ten, out ngay) || ngay >= moc)
                {
                    continue;
                }

                // Ten da khop dung mau messages_p + 8 chu so (TryDocNgay) nen ghep thang vao DDL an toan.
#pragma warning disable CA2100
                await using (NpgsqlCommand cmd = Lenh(db, tx, "DROP TABLE IF EXISTS " + ten))
#pragma warning restore CA2100
                {
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                bo++;
            }

            if (bo > 0)
            {
                _logger.LogInformation("Tro ly: bo {So} phan vung messages truoc ngay {Moc}", bo, moc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }

            return bo;
        }

        private static string MocSql(DateOnly ngay)
        {
            return ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 00:00:00+00";
        }

        private static NpgsqlCommand Lenh(AssistantDbContext db, IDbContextTransaction tx, string sql)
        {
            NpgsqlConnection ketNoi = (NpgsqlConnection)db.Database.GetDbConnection();
            NpgsqlTransaction giaoDich = (NpgsqlTransaction)tx.GetDbTransaction();
            return new NpgsqlCommand(sql, ketNoi, giaoDich);
        }
    }
}
