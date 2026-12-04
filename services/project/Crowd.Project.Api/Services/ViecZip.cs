using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Viec nen "giai nen mot file ZIP anh" (kind = zip_import, kien truc 3.41 / 3.46). Doanh nghiep xin link ky san,
    /// PUT thang len MinIO ("{projectId}/zip/{guid}.zip"), roi dang ky viec nay (202). Mot dong trong bang jobs:
    ///   dedupe_key = khoa file ZIP (UNIQUE rieng cho loai nay: mot file chi giai nen mot lan),
    ///   payload = ThamSoZip, progress = so file trong ZIP da doc, result = KetQuaZip.
    /// Moi anh hop le thanh mot mau ready trong MOT SaveChanges cung luc chot viec.
    /// </summary>
    public static class ViecZip
    {
        public const string Loai = "zip_import";

        /// <summary>Tien to khoa ZIP cua mot du an — UploadService cap khoa, Tao kiem lai (chong dung file du an khac).</summary>
        public static string TienToKhoa(Guid projectId)
        {
            return projectId.ToString() + "/zip/";
        }

        public static BackgroundJob Tao(Guid projectId, string storageKey, string? tenGoc, long sizeBytes, Guid? nguoiYeuCau, DateTimeOffset luc, QuyDinhDuLieu quyDinh)
        {
            if (quyDinh == null)
            {
                throw new ArgumentNullException(nameof(quyDinh));
            }

            string khoa = storageKey == null ? string.Empty : storageKey.Trim();
            if (!khoa.StartsWith(TienToKhoa(projectId), StringComparison.Ordinal)
                || !khoa.EndsWith(".zip", StringComparison.Ordinal)
                || khoa.Contains("..", StringComparison.Ordinal)
                || khoa.Length > BackgroundJob.DoDaiKhoaToiDa)
            {
                // Chan dung file cua du an khac / file khong phai ZIP da cap link (BOLA).
                throw new InvalidValueException("khoa_zip_khong_hop_le", "File ZIP không thuộc dự án này (dùng đúng key nhận được khi xin link upload).");
            }

            if (sizeBytes <= 0)
            {
                throw new InvalidValueException("zip_rong", "File ZIP rỗng.");
            }

            string ten = string.IsNullOrWhiteSpace(tenGoc) ? "anh.zip" : tenGoc.Trim();
            if (ten.Length > quyDinh.DoDaiTenMauToiDa)
            {
                ten = ten.Substring(0, quyDinh.DoDaiTenMauToiDa);
            }

            ThamSoZip thamSo = new ThamSoZip { StorageKey = khoa, OriginalName = ten, SizeBytes = sizeBytes };
            return BackgroundJob.Tao(Loai, projectId, khoa, thamSo, nguoiYeuCau, luc);
        }

        /// <summary>
        /// Ma mau CO DINH cho anh thu <paramref name="viTri"/> trong ZIP: lam lai viec (thu lai sau loi, worker chet giua
        /// chung) thi anh ghi de dung khoa cu trong kho thay vi de lai file mo coi. Dang UUID v8 (RFC 9562) tu SHA-256.
        /// </summary>
        public static Guid MaMauCuaAnh(Guid jobId, int viTri)
        {
            if (viTri < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(viTri));
            }

            byte[] bam = SHA256.HashData(Encoding.UTF8.GetBytes(jobId.ToString("N") + ":" + viTri.ToString(CultureInfo.InvariantCulture)));
            byte[] g = new byte[16];
            Array.Copy(bam, g, 16);

            // Big-endian theo RFC: byte 6 = version (8), byte 8 = variant (10xx).
            g[6] = (byte)((g[6] & 0x0F) | 0x80);
            g[8] = (byte)((g[8] & 0x3F) | 0x80);
            return new Guid(g, true);
        }
    }

    /// <summary>payload cua viec zip_import.</summary>
    public sealed class ThamSoZip
    {
        /// <summary>Khoa file ZIP trong kho: "{projectId}/zip/{guid}.zip".</summary>
        public string StorageKey { get; set; } = string.Empty;

        /// <summary>Ten file ZIP goc — chi de hien thi.</summary>
        public string OriginalName { get; set; } = string.Empty;

        public long SizeBytes { get; set; }
    }

    /// <summary>result cua viec zip_import khi done.</summary>
    public sealed class KetQuaZip
    {
        /// <summary>So anh hop le thanh mau.</summary>
        public int ImageCount { get; set; }

        /// <summary>So file bo qua: khong phai anh jpg / png / webp, qua lon, trung noi dung.</summary>
        public int SkippedCount { get; set; }
    }
}
