using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.Project.Api.Services;

namespace Crowd.Project.Api.Workers
{
    // Handler cua bo chay viec nen dung chung (JobWorker, kien truc 3.46). Moi loai viec cua project-svc mot handler;
    // phan nghiep vu nam o service tuong ung.

    /// <summary>kind = export: gop ket qua, dung file, luu MinIO.</summary>
    public sealed class XuatFileHandler : IJobHandler
    {
        private readonly ExportService _xuat;

        public XuatFileHandler(ExportService xuat)
        {
            if (xuat == null)
            {
                throw new ArgumentNullException(nameof(xuat));
            }

            _xuat = xuat;
        }

        public string Kind
        {
            get { return ViecXuat.Loai; }
        }

        public Task XuLyAsync(BackgroundJob job, CancellationToken ct)
        {
            return _xuat.TaoFileAsync(job, ct);
        }

        public Task DonDepKhiHongAsync(BackgroundJob job, CancellationToken ct)
        {
            // File chi luu o buoc cuoi; lan hong khong de lai gi (khoa file la cua chinh lan nay, lan sau ghi de).
            return Task.CompletedTask;
        }
    }

    /// <summary>kind = zip_import: giai nen ZIP anh thanh mau.</summary>
    public sealed class GiaiNenZipHandler : IJobHandler
    {
        private readonly ZipImporter _zip;

        public GiaiNenZipHandler(ZipImporter zip)
        {
            if (zip == null)
            {
                throw new ArgumentNullException(nameof(zip));
            }

            _zip = zip;
        }

        public string Kind
        {
            get { return ViecZip.Loai; }
        }

        public Task XuLyAsync(BackgroundJob job, CancellationToken ct)
        {
            return _zip.XuLyAsync(job, ct);
        }

        public Task DonDepKhiHongAsync(BackgroundJob job, CancellationToken ct)
        {
            return _zip.XoaZipAsync(job);
        }
    }
}
