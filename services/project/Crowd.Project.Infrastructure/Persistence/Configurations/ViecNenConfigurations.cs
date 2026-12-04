using System;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.Project.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crowd.Project.Infrastructure.Persistence.Configurations
{
    // Viec chay nen cua project-svc (kien truc 3.41, bang viec chung 3.46): tao file ket qua (kind = export), giai nen
    // ZIP anh (kind = zip_import). Cot va rang buoc chung o BackgroundJobConfiguration (shared); o day chi them phan
    // rieng cua project-svc.

    /// <summary>Ten rang buoc UNIQUE ma code nghiep vu bat loi theo ten (PostgresErrors.IsUniqueViolation).</summary>
    public static class TenRangBuoc
    {
        /// <summary>Mot file ZIP chi dang ky MOT lan (ca khi da giai nen xong).</summary>
        public const string ZipTheoKhoa = "ux_jobs_zip_khoa";
    }

    public sealed class ViecNenRiengConfiguration : IEntityTypeConfiguration<BackgroundJob>
    {
        public void Configure(EntityTypeBuilder<BackgroundJob> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            // Viec xoa theo du an — xoa du an nhap thi khong con viec treo.
            builder.HasOne<LabelingProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);

            // Gui lai cung key (bam hai lan, mang chap chon) khong giai nen hai lan.
            builder.HasIndex(x => x.DedupeKey)
                .IsUnique()
                .HasFilter("kind = 'zip_import'")
                .HasDatabaseName(TenRangBuoc.ZipTheoKhoa);
        }
    }
}
