using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Persistence.Locks
{
    /// <summary>
    /// Bao quanh cac buoc KHOI DONG cua mot service C# (migration, role doc cheo, seed, khoi tao setting) bang MOT khoa tu
    /// van tren chinh database cua service: nhieu ban len cung luc (K8s: &gt;= 2 ban, cuon chieu) thi chay NOI TIEP, khong
    /// chay chong — khong con "role already exists", "tuple concurrently updated", "duplicate key" lam pod chet roi tu
    /// khoi dong lai. Ban den sau cho toi khi ban truoc xong; buoc seed vi the van phai idempotent (ban sau thay "da co").
    ///
    /// Khong thay khoa bang lich su migration cua EF (no van ton tai): khoa nay bao ca phan NGOAI migration.
    /// </summary>
    public static class KhoaKhoiDong
    {
        /// <summary>Ma khoa chung cho moi service (moi service mot database rieng nen khong dung nhau).</summary>
        public const long Ma = 3_900_001;

        /// <summary>Cho toi da — het thi pod chet va K8s khoi dong lai (ban giu khoa treo qua lau).</summary>
        public static readonly TimeSpan ChoToiDa = TimeSpan.FromMinutes(10);

        private static readonly TimeSpan NhipThu = TimeSpan.FromMilliseconds(500);

        public static async Task ChayAsync(DbContext db, ILogger logger, Func<Task> viec, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            string? chuoi = db.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(chuoi))
            {
                throw new InvalidOperationException("DbContext khong co chuoi ket noi.");
            }

            await ChayAsync(chuoi, logger, viec, ct);
        }

        public static async Task ChayAsync(string chuoiKetNoi, ILogger logger, Func<Task> viec, CancellationToken ct)
        {
            if (viec == null)
            {
                throw new ArgumentNullException(nameof(viec));
            }

            await using (KhoaTuVan khoa = await KhoaTuVan.LayCoChoAsync(chuoiKetNoi, Ma, ChoToiDa, NhipThu, logger, ct))
            {
                await viec();
            }
        }
    }
}
