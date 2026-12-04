using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Tao file ket qua CHAY NEN (kien truc 3.41, bang viec chung 3.46):
    ///
    ///   POST .../exports {format}  → kiem quyen + kiem dinh dang hop du an (400 ngay) → dong jobs (kind = export,
    ///                                queued) → 202.
    ///   JobWorker → XuatFileHandler → TaoFileAsync: gop ket qua → dung file → luu MinIO → done | failed
    ///                                (loi ky thuat thi bo chay viec thu lai, het jobs.max_attempts thi failed).
    ///   GET .../exports[/{id}]     → trang thai (API tra "ready" cho viec done — giu nguyen hop dong cu).
    ///   GET .../exports/{id}/file  → tai file (qua service, chi chu du an — khong phat link MinIO).
    ///
    /// Thoi gian gop ket qua / dung ZIP khong con nam trong request: du an lon bao nhieu thi request van tra ngay.
    /// </summary>
    public sealed class ExportService
    {
        /// <summary>So lan tao file tra ve trong danh sach (moi dinh dang chi giu lan moi nhat nen it khi cham).</summary>
        private const int SoLanToiDa = 50;

        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly AnnotationService _ketQua;
        private readonly IObjectStorage _storage;
        private readonly TimeProvider _clock;
        private readonly ILogger<ExportService> _logger;

        public ExportService(
            ProjectDbContext db,
            ProjectAccessService access,
            AnnotationService ketQua,
            IObjectStorage storage,
            TimeProvider clock,
            ILogger<ExportService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (ketQua == null)
            {
                throw new ArgumentNullException(nameof(ketQua));
            }

            if (storage == null)
            {
                throw new ArgumentNullException(nameof(storage));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _access = access;
            _ketQua = ketQua;
            _storage = storage;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // API
        // =====================================================================

        /// <summary>
        /// Doanh nghiep bam tao file. Dang co lan cung dinh dang chua xong → tra lai lan do (bam hai lan khong gop hai
        /// lan). Lan hong / qua han cu cua dinh dang nay bi xoa: moi dinh dang chi giu lan moi nhat.
        /// </summary>
        public async Task<ExportJobResponse> YeuCauAsync(Guid projectId, TaoFileXuatRequest? body, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayChoChuAsync(projectId, caller, ct);
            if (duAn.LabelSchema == null)
            {
                throw new RuleViolationException("chua_co_tap_nhan", "Dự án chưa có tập nhãn.");
            }

            string dinhDang = XuatKetQua.ChuanHoa(body == null ? null : body.Format);
            XuatKetQua.KiemHopDuAn(duAn.LabelSchema, dinhDang);

            DateTimeOffset bayGio = _clock.GetUtcNow();

            List<BackgroundJob> cungDinhDang = await CuaDuAn(projectId)
                .Where(j => j.DedupeKey == dinhDang && j.State != TrangThaiViec.Xong)
                .ToListAsync(ct);

            BackgroundJob? dangChay = cungDinhDang
                .Where(j => j.DangCho())
                .OrderByDescending(j => j.CreatedAt)
                .FirstOrDefault();
            if (dangChay != null)
            {
                return TaoResponse(dangChay);
            }

            // Lan hong cu cua dinh dang nay: bo (moi dinh dang chi giu lan moi nhat).
            _db.Jobs.RemoveRange(cungDinhDang);

            BackgroundJob job = ViecXuat.Tao(projectId, dinhDang, caller.UserId, bayGio);
            _db.Jobs.Add(job);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, BackgroundJobConfiguration.ViecDangChay))
            {
                // Hai lan bam cung luc: lan kia vua tao xong — tra lai lan do.
                _db.ChangeTracker.Clear();
                BackgroundJob? kia = await CuaDuAn(projectId).AsNoTracking()
                    .Where(j => j.DedupeKey == dinhDang && (j.State == TrangThaiViec.ChoXuLy || j.State == TrangThaiViec.DangXuLy))
                    .FirstOrDefaultAsync(ct);
                if (kia == null)
                {
                    throw;
                }

                return TaoResponse(kia);
            }

            _logger.LogInformation("Yeu cau tao file {Format} cho du an {ProjectId}: viec {JobId}", dinhDang, projectId, job.Id);
            return TaoResponse(job);
        }

        /// <summary>Cac lan tao file cua du an, moi nhat truoc.</summary>
        public async Task<IReadOnlyList<ExportJobResponse>> DanhSachAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            await _access.LayChoChuAsync(projectId, caller, ct);

            List<BackgroundJob> ds = await CuaDuAn(projectId).AsNoTracking()
                .OrderByDescending(j => j.CreatedAt)
                .Take(SoLanToiDa)
                .ToListAsync(ct);

            return ds.Select(TaoResponse).ToList();
        }

        public async Task<ExportJobResponse> ChiTietAsync(Guid projectId, Guid jobId, Caller caller, CancellationToken ct)
        {
            await _access.LayChoChuAsync(projectId, caller, ct);
            BackgroundJob job = await LayJobAsync(projectId, jobId, ct);
            return TaoResponse(job);
        }

        /// <summary>Mo luong doc file da tao — controller tra thang ve client (khong nap ca file vao RAM).</summary>
        public async Task<FileXuatDangMo> MoFileAsync(Guid projectId, Guid jobId, Caller caller, CancellationToken ct)
        {
            await _access.LayChoChuAsync(projectId, caller, ct);
            BackgroundJob job = await LayJobAsync(projectId, jobId, ct);
            KetQuaXuat? kq = job.State == TrangThaiViec.Xong ? job.DocKetQua<KetQuaXuat>() : null;
            if (kq == null)
            {
                throw new RuleViolationException("file_chua_san_sang", "File chưa tạo xong (" + TrangThaiApi(job) + ").");
            }

            ThongTinFile? tt = await _storage.ThongTinAsync(kq.StorageKey, ct);
            if (tt == null)
            {
                // Du an dong qua han giu file (doanh nghiep dong y xoa file) — kho da don.
                throw new RuleViolationException("file_khong_con", "File không còn trong kho. Bấm tạo lại để có file mới.");
            }

            Stream luong = await _storage.MoDocAsync(kq.StorageKey, ct);
            return new FileXuatDangMo(luong, kq.ContentType, kq.FileName, tt.SizeBytes);
        }

        // =====================================================================
        // VIEC NEN (XuatFileHandler goi)
        // =====================================================================

        /// <summary>
        /// Lam viec export da o trang thai processing (JobWorker vua nhan). Tu chot viec + xoa lan cu trong MOT
        /// SaveChanges.
        ///
        /// Ket cuc:
        ///   - loi nghiep vu (du an mat tap nhan, dinh dang khong con hop) → ViecNenLoiException: failed ngay.
        ///   - loi ky thuat (MinIO / quality-svc tam sap) → nem tiep: bo chay viec thu lai, het luot thi failed.
        /// Lam lai la vo hai: file ghi de cung khoa.
        /// </summary>
        public async Task TaoFileAsync(BackgroundJob job, CancellationToken ct)
        {
            if (job == null)
            {
                throw new ArgumentNullException(nameof(job));
            }

            string dinhDang = ViecXuat.DinhDang(job);
            LabelingProject? duAn = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == job.ProjectId, ct);
            if (duAn == null)
            {
                throw new ViecNenLoiException("Dự án không còn.");
            }

            ProjectResultsResponse kq;
            ExportFile file;
            try
            {
                kq = await _ketQua.KetQuaCuaDuAnAsync(duAn, ct);
                file = XuatKetQua.Dung(kq, LabelSchema.Doc(kq.LabelSchema), dinhDang);
            }
            catch (DomainException ex)
            {
                _logger.LogWarning("Khong tao duoc file {Format} cho du an {ProjectId}: {LyDo}", dinhDang, job.ProjectId, ex.Message);
                throw new ViecNenLoiException(ex.Message);
            }
            catch (LabelFormatException ex)
            {
                _logger.LogWarning("Khong tao duoc file {Format} cho du an {ProjectId}: {LyDo}", dinhDang, job.ProjectId, ex.Message);
                throw new ViecNenLoiException(ex.Message);
            }

            string dauVanTay = XuatKetQua.DauVanTay(kq);

            // Cac lan xong truoc cua dinh dang nay — moi dinh dang chi giu lan moi nhat.
            List<BackgroundJob> cu = await CuaDuAn(job.ProjectId)
                .Where(j => j.DedupeKey == dinhDang && j.Id != job.Id && j.State == TrangThaiViec.Xong)
                .OrderByDescending(j => j.CreatedAt)
                .ToListAsync(ct);
            KetQuaXuat? truoc = cu.Count == 0 ? null : cu[0].DocKetQua<KetQuaXuat>();

            // Ket qua chua doi tu lan truoc va file cu con trong kho → dung lai, khong luu ban moi.
            string khoa;
            long kichThuoc;
            bool dungLai = truoc != null && truoc.Fingerprint == dauVanTay && await _storage.ThongTinAsync(truoc.StorageKey, ct) != null;
            if (dungLai)
            {
                khoa = truoc!.StorageKey;
                kichThuoc = truoc.SizeBytes;
            }
            else
            {
                khoa = ViecXuat.KhoaFileMoi(job, XuatKetQua.Duoi(file.TenFile, job.ProjectId));
                await _storage.LuuAsync(khoa, file.NoiDung, file.ContentType, ct);
                kichThuoc = file.NoiDung.LongLength;
            }

            job.HoanTat(
                new KetQuaXuat
                {
                    StorageKey = khoa,
                    FileName = file.TenFile,
                    ContentType = file.ContentType,
                    SizeBytes = kichThuoc,
                    Fingerprint = dauVanTay,
                    SampleCount = kq.SampleCount,
                },
                _clock.GetUtcNow());

            List<string> fileCu = new List<string>();
            foreach (BackgroundJob j in cu)
            {
                KetQuaXuat? k = j.DocKetQua<KetQuaXuat>();
                if (k != null && k.StorageKey != khoa && !fileCu.Contains(k.StorageKey))
                {
                    fileCu.Add(k.StorageKey);
                }
            }

            _db.Jobs.RemoveRange(cu);
            await _db.SaveChangesAsync(ct);

            foreach (string k in fileCu)
            {
                await XoaFileAsync(k);
            }

            _logger.LogInformation(
                "Tao xong file {Format} cho du an {ProjectId}: {SoMau} mau, {Byte} byte{DungLai}",
                dinhDang,
                job.ProjectId,
                kq.SampleCount,
                kichThuoc,
                dungLai ? " (dung lai file cu — ket qua chua doi)" : string.Empty);
        }

        // =====================================================================
        // Ham phu tro
        // =====================================================================

        private async Task XoaFileAsync(string khoa)
        {
            try
            {
                await _storage.XoaAsync(khoa, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // File cu chi ton cho; dong job da bo nen khong ai tai lai duoc.
                _logger.LogWarning(ex, "Khong xoa duoc file ket qua cu {Key}", khoa);
            }
        }

        private IQueryable<BackgroundJob> CuaDuAn(Guid projectId)
        {
            return _db.Jobs.Where(j => j.ProjectId == projectId && j.Kind == ViecXuat.Loai);
        }

        private async Task<BackgroundJob> LayJobAsync(Guid projectId, Guid jobId, CancellationToken ct)
        {
            BackgroundJob? job = await CuaDuAn(projectId).AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (job == null)
            {
                throw new NotFoundException("Không tìm thấy lần tạo file này.");
            }

            return job;
        }

        /// <summary>Trang thai cho API: viec done tra "ready" (hop dong cu cua frontend).</summary>
        private static string TrangThaiApi(BackgroundJob j)
        {
            return j.State == TrangThaiViec.Xong ? "ready" : j.State;
        }

        private static ExportJobResponse TaoResponse(BackgroundJob j)
        {
            string trangThai = TrangThaiApi(j);
            KetQuaXuat? kq = j.DocKetQua<KetQuaXuat>();
            return new ExportJobResponse
            {
                Id = j.Id,
                ProjectId = j.ProjectId,
                Format = ViecXuat.DinhDang(j),
                Status = trangThai,
                FileName = kq == null ? null : kq.FileName,
                SizeBytes = kq == null ? null : kq.SizeBytes,
                SampleCount = kq == null ? null : kq.SampleCount,
                Error = j.State == TrangThaiViec.Loi || j.State == TrangThaiViec.ChoXuLy ? j.Error : null,
                CreatedAt = j.CreatedAt,
                FinishedAt = j.FinishedAt,
                DownloadPath = j.State == TrangThaiViec.Xong
                    ? "/annotations/projects/" + j.ProjectId + "/exports/" + j.Id + "/file"
                    : null,
            };
        }
    }

    /// <summary>File ket qua dang mo de tra ve client — controller Dispose luong sau khi gui xong.</summary>
    public sealed class FileXuatDangMo
    {
        public FileXuatDangMo(Stream luong, string contentType, string tenFile, long kichThuoc)
        {
            Luong = luong;
            ContentType = contentType;
            TenFile = tenFile;
            KichThuoc = kichThuoc;
        }

        public Stream Luong { get; }

        public string ContentType { get; }

        public string TenFile { get; }

        public long KichThuoc { get; }
    }
}
