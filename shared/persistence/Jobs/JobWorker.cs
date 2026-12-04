using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Persistence.Jobs
{
    /// <summary>
    /// BO CHAY VIEC NEN dung chung (kien truc 3.46). Moi vong:
    ///
    ///   1. Nhan MOT viec (SQL tho, FOR UPDATE SKIP LOCKED — nhieu ban sao khong tranh nhau): viec queued da toi han
    ///      thu, HOAC viec processing qua jobs.lease (worker truoc chet giua chung). Dat processing, attempts + 1,
    ///      commit ngay de giao dien thay "dang lam".
    ///   2. Goi handler theo kind trong scope moi. Handler tu chot done / failed cung transaction voi du lieu nghiep vu.
    ///   3. Handler nem loi: ViecNenLoiException → failed ngay; loi khac → con luot thi ve queued, thu lai sau
    ///      30 giay × 2^(lan - 1) (toi da 10 phut); het jobs.max_attempts → failed + handler don thu con lai.
    ///   4. Het viec: nghi jobs.worker_idle.
    ///
    /// Service tat giua chung: viec dang lam ve queued, khong tinh lan thu do.
    /// </summary>
    public sealed class JobWorker<TDbContext> : BackgroundService
        where TDbContext : DbContext
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<JobWorker<TDbContext>> _logger;

        public JobWorker(IServiceScopeFactory scopes, ISettings settings, TimeProvider clock, ILogger<JobWorker<TDbContext>> logger)
        {
            if (scopes == null)
            {
                throw new ArgumentNullException(nameof(scopes));
            }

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

            _scopes = scopes;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            string[] loai = DocLoaiViec();
            if (loai.Length == 0)
            {
                _logger.LogWarning("Khong co handler viec nen nao — JobWorker khong chay");
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                bool coViec = false;
                try
                {
                    await DanhDauViecQuaHanAsync(stoppingToken);
                    coViec = await ChayMotViecAsync(loai, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Bo chay viec nen loi, thu lai vong sau");
                }

                if (!coViec)
                {
                    try
                    {
                        await ChoTheoSetting.ChoAsync(_settings, SettingKeys.JobsWorkerIdle, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>Nhan va lam MOT viec. false = khong co viec nao toi han.</summary>
        public async Task<bool> ChayMotViecAsync(IReadOnlyCollection<string> loai, CancellationToken ct)
        {
            Guid? id = await NhanViecAsync(loai, ct);
            if (id == null)
            {
                return false;
            }

            try
            {
                using (IServiceScope scope = _scopes.CreateScope())
                {
                    TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                    BackgroundJob? job = await db.Set<BackgroundJob>().FirstOrDefaultAsync(j => j.Id == id.Value, ct);
                    if (job == null)
                    {
                        // Du an vua xoa (viec xoa theo cascade).
                        return true;
                    }

                    IJobHandler handler = TimHandler(scope.ServiceProvider, job.Kind);
                    await handler.XuLyAsync(job, ct);

                    if (job.State == TrangThaiViec.DangXuLy)
                    {
                        // Handler quen chot: coi nhu loi he thong, khong de viec treo.
                        db.ChangeTracker.Clear();
                        throw new InvalidOperationException("Handler " + job.Kind + " khong chot viec " + job.Id);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await GhiKetCucAsync(id.Value, j => j.TraLai(), null, CancellationToken.None);
                throw;
            }
            catch (ViecNenLoiException ex)
            {
                await GhiKetCucAsync(id.Value, j => j.Loi(ex.Message, _clock.GetUtcNow()), null, CancellationToken.None);
            }
            catch (Exception ex)
            {
                int toiDa = _settings.SoNguyen(SettingKeys.JobsMaxAttempts);
                _logger.LogWarning(ex, "Viec nen {JobId} loi ky thuat", id.Value);
                await GhiKetCucAsync(
                    id.Value,
                    j =>
                    {
                        if (j.Attempts >= toiDa)
                        {
                            j.Loi("Lỗi hệ thống, đã thử " + j.Attempts + " lần không được. Bấm làm lại sau.", _clock.GetUtcNow());
                        }
                        else
                        {
                            j.ThuLaiSau("Lỗi tạm thời, đang thử lại: " + ex.Message, _clock.GetUtcNow() + GianCachThuLai.Tinh(j.Attempts));
                        }
                    },
                    ex,
                    CancellationToken.None);
            }

            return true;
        }

        private async Task<Guid?> NhanViecAsync(IReadOnlyCollection<string> loai, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset hetLease = bayGio - _settings.ThoiGian(SettingKeys.JobsLease);
            int toiDa = _settings.SoNguyen(SettingKeys.JobsMaxAttempts);

            using (IServiceScope scope = _scopes.CreateScope())
            {
                TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                DbConnection conn = db.Database.GetDbConnection();
                await db.Database.OpenConnectionAsync(ct);
                try
                {
                    using (DbCommand cmd = conn.CreateCommand())
                    {
                        cmd.CommandText =
                            "UPDATE jobs SET state = 'processing', started_at = @now, attempts = attempts + 1, progress = 0 " +
                            "WHERE id = (SELECT id FROM jobs WHERE kind = ANY(@kinds) AND (" +
                            "(state = 'queued' AND (next_attempt_at IS NULL OR next_attempt_at <= @now)) " +
                            "OR (state = 'processing' AND started_at < @lease AND attempts < @max)) " +
                            "ORDER BY created_at, id LIMIT 1 FOR UPDATE SKIP LOCKED) RETURNING id";
                        ThemThamSo(cmd, "now", bayGio);
                        ThemThamSo(cmd, "lease", hetLease);
                        ThemThamSo(cmd, "max", toiDa);
                        ThemThamSo(cmd, "kinds", loai.ToArray());
                        object? kq = await cmd.ExecuteScalarAsync(ct);
                        return kq == null || kq is DBNull ? null : (Guid)kq;
                    }
                }
                finally
                {
                    await db.Database.CloseConnectionAsync();
                }
            }
        }

        /// <summary>Viec processing qua lease ma da het luot thu (worker chet lien tiep): failed + don thu.</summary>
        private async Task DanhDauViecQuaHanAsync(CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset hetLease = bayGio - _settings.ThoiGian(SettingKeys.JobsLease);
            int toiDa = _settings.SoNguyen(SettingKeys.JobsMaxAttempts);

            using (IServiceScope scope = _scopes.CreateScope())
            {
                TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                List<BackgroundJob> ket = await db.Set<BackgroundJob>()
                    .Where(j => j.State == TrangThaiViec.DangXuLy && j.StartedAt < hetLease && j.Attempts >= toiDa)
                    .ToListAsync(ct);
                foreach (BackgroundJob j in ket)
                {
                    j.Loi("Việc chạy quá lâu không xong sau " + j.Attempts + " lần. Bấm làm lại.", bayGio);
                }

                if (ket.Count == 0)
                {
                    return;
                }

                await db.SaveChangesAsync(ct);
                foreach (BackgroundJob j in ket)
                {
                    _logger.LogWarning("Viec nen {JobId} ({Kind}) qua lease {Lan} lan — danh dau failed", j.Id, j.Kind, j.Attempts);
                    await DonDepAsync(scope.ServiceProvider, j);
                }
            }
        }

        private async Task GhiKetCucAsync(Guid id, Action<BackgroundJob> ghi, Exception? loiKyThuat, CancellationToken ct)
        {
            try
            {
                using (IServiceScope scope = _scopes.CreateScope())
                {
                    TDbContext db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                    BackgroundJob? job = await db.Set<BackgroundJob>().FirstOrDefaultAsync(j => j.Id == id, ct);
                    if (job == null || job.State != TrangThaiViec.DangXuLy)
                    {
                        return;
                    }

                    ghi(job);
                    await db.SaveChangesAsync(ct);

                    if (job.State == TrangThaiViec.Loi)
                    {
                        _logger.LogWarning("Viec nen {JobId} ({Kind}) failed: {LyDo}", job.Id, job.Kind, job.Error);
                        if (loiKyThuat != null)
                        {
                            await DonDepAsync(scope.ServiceProvider, job);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Khong ghi duoc ket cuc: viec o lai processing, qua lease thi worker lay lai.
                _logger.LogError(ex, "Khong ghi duoc ket cuc viec nen {JobId}", id);
            }
        }

        private async Task DonDepAsync(IServiceProvider sp, BackgroundJob job)
        {
            try
            {
                await TimHandler(sp, job.Kind).DonDepKhiHongAsync(job, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Don dep viec nen {JobId} that bai", job.Id);
            }
        }

        private string[] DocLoaiViec()
        {
            using (IServiceScope scope = _scopes.CreateScope())
            {
                return scope.ServiceProvider.GetServices<IJobHandler>().Select(h => h.Kind).Distinct().ToArray();
            }
        }

        private static IJobHandler TimHandler(IServiceProvider sp, string kind)
        {
            IJobHandler? h = sp.GetServices<IJobHandler>().FirstOrDefault(x => x.Kind == kind);
            if (h == null)
            {
                throw new InvalidOperationException("Khong co handler cho viec loai " + kind);
            }

            return h;
        }

        private static void ThemThamSo(DbCommand cmd, string ten, object giaTri)
        {
            DbParameter p = cmd.CreateParameter();
            p.ParameterName = ten;
            p.Value = giaTri;
            cmd.Parameters.Add(p);
        }
    }

    /// <summary>Gian cach thu lai viec nen sau lan thu thu N: 30 giay, 1 phut, 2 phut... toi da 10 phut.</summary>
    public static class GianCachThuLai
    {
        private static readonly TimeSpan LuiDau = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan LuiToiDa = TimeSpan.FromMinutes(10);

        public static TimeSpan Tinh(int lan)
        {
            int mu = Math.Clamp(lan - 1, 0, 10);
            TimeSpan t = TimeSpan.FromTicks(LuiDau.Ticks * (1L << mu));
            return t > LuiToiDa ? LuiToiDa : t;
        }
    }
}
