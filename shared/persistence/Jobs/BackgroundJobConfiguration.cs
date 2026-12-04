using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crowd.BuildingBlocks.Persistence.Jobs
{
    /// <summary>
    /// Anh xa BackgroundJob sang bang "jobs" (kien truc 3.46). Service nao co viec nen thi goi trong OnModelCreating;
    /// rang buoc rieng cua service (khoa ngoai toi bang du an, UNIQUE rieng mot loai viec) them o phia service.
    /// </summary>
    public sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
    {
        /// <summary>Ten rang buoc de code nghiep vu bat loi trung (PostgresErrors.IsUniqueViolation).</summary>
        public const string ViecDangChay = "ux_jobs_dang_chay";

        public void Configure(EntityTypeBuilder<BackgroundJob> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.ToTable("jobs");

            // Ten cot snake_case tuong minh: worker nhan viec bang SQL tho (FOR UPDATE SKIP LOCKED).
            builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(30).IsRequired();
            builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
            builder.Property(x => x.DedupeKey).HasColumnName("dedupe_key").HasMaxLength(BackgroundJob.DoDaiKhoaToiDa).IsRequired();
            builder.Property(x => x.State).HasColumnName("state").HasMaxLength(20).IsRequired();
            builder.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            builder.Property(x => x.Result).HasColumnName("result").HasColumnType("jsonb");
            builder.Property(x => x.Progress).HasColumnName("progress").IsRequired();
            builder.Property(x => x.RequestedBy).HasColumnName("requested_by");
            builder.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
            builder.Property(x => x.Error).HasColumnName("error").HasMaxLength(BackgroundJob.DoDaiLoiToiDa);
            builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            builder.Property(x => x.StartedAt).HasColumnName("started_at");
            builder.Property(x => x.FinishedAt).HasColumnName("finished_at");
            builder.Property(x => x.ExpiresAt).HasColumnName("expires_at");

            // Moi (loai, du an, khoa) chi MOT viec dang cho / dang chay: bam hai lan, hai tab cung luc → lan sau dung
            // rang buoc nay va nhan lai viec dang chay.
            builder.HasIndex(x => new { x.Kind, x.ProjectId, x.DedupeKey })
                .IsUnique()
                .HasFilter("state IN ('queued','processing')")
                .HasDatabaseName(ViecDangChay);

            // Worker tim viec: index bo phan chi chua viec chua xong (thuong vai dong).
            builder.HasIndex(x => x.CreatedAt)
                .HasFilter("state IN ('queued','processing')")
                .HasDatabaseName("ix_jobs_cho");

            // Giao dien: viec cua mot du an theo loai, moi nhat truoc.
            builder.HasIndex(x => new { x.ProjectId, x.Kind, x.CreatedAt }).HasDatabaseName("ix_jobs_project");

            builder.ToTable(t => t.HasCheckConstraint(
                "ck_jobs_state",
                "state IN ('queued','processing','done','failed')"));
        }
    }
}
