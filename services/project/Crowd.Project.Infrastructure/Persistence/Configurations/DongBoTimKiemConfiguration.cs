using System;
using Crowd.Project.Domain.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crowd.Project.Infrastructure.Persistence.Configurations
{
    /// <summary>
    /// Hang doi dong bo index tim kiem (3.62). KHONG co khoa ngoai toi projects: du an bi xoa van phai xu ly de xoa tai lieu
    /// khoi index. Chi muc doc cua worker (ix_search_sync_queue_den_han, tren coalesce(next_attempt_at, '-infinity') + changed_at)
    /// la chi muc BIEU THUC nen EF khong khai duoc — nam trong migration DongBoTimKiemQuaHangDoi.
    /// </summary>
    public sealed class MucDongBoTimKiemConfiguration : IEntityTypeConfiguration<MucDongBoTimKiem>
    {
        public void Configure(EntityTypeBuilder<MucDongBoTimKiem> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.ToTable("search_sync_queue");
            builder.HasKey(x => x.ProjectId);
            builder.Property(x => x.ProjectId).HasColumnName("project_id").ValueGeneratedNever();
            builder.Property(x => x.Version).HasColumnName("version").IsRequired();
            builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
            builder.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
        }
    }
}
