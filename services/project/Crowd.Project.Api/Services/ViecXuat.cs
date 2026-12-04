using System;
using Crowd.BuildingBlocks.Persistence.Jobs;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Viec nen "tao file ket qua" (kind = export, kien truc 3.41 / 3.46). Mot dong trong bang jobs:
    ///   dedupe_key = dinh dang (moi dinh dang chi mot lan dang tao), payload = ThamSoXuat, result = KetQuaXuat.
    /// File xong luu MinIO tai "{projectId}/exports/{jobId}{duoi}"; ket qua chua doi thi dung lai file lan truoc.
    /// </summary>
    public static class ViecXuat
    {
        public const string Loai = "export";

        public static BackgroundJob Tao(Guid projectId, string dinhDang, Guid? nguoiYeuCau, DateTimeOffset luc)
        {
            if (string.IsNullOrWhiteSpace(dinhDang) || dinhDang.Length > 30)
            {
                throw new ArgumentException("Thieu dinh dang.", nameof(dinhDang));
            }

            ThamSoXuat thamSo = new ThamSoXuat { Format = dinhDang };
            return BackgroundJob.Tao(Loai, projectId, dinhDang, thamSo, nguoiYeuCau, luc);
        }

        public static string DinhDang(BackgroundJob job)
        {
            return job.DedupeKey;
        }

        /// <summary>Khoa file moi cho lan xuat nay (duoi theo dinh dang, vd ".yolo.zip").</summary>
        public static string KhoaFileMoi(BackgroundJob job, string duoi)
        {
            return job.ProjectId.ToString() + "/exports/" + job.Id.ToString() + duoi;
        }
    }

    /// <summary>payload cua viec export.</summary>
    public sealed class ThamSoXuat
    {
        /// <summary>Dinh dang da chuan hoa (chu thuong): json, csv, coco, yolo...</summary>
        public string Format { get; set; } = string.Empty;
    }

    /// <summary>result cua viec export khi done.</summary>
    public sealed class KetQuaXuat
    {
        /// <summary>Khoa file trong kho. Hai lan xuat cung ket qua co the dung chung mot khoa.</summary>
        public string StorageKey { get; set; } = string.Empty;

        /// <summary>Ten goi y khi tai ve.</summary>
        public string FileName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        /// <summary>SHA-256 cua ket qua gop (khong phai cua file) — trung thi dung lai file cu.</summary>
        public string Fingerprint { get; set; } = string.Empty;

        /// <summary>So mau co ket qua trong file.</summary>
        public int SampleCount { get; set; }
    }
}
