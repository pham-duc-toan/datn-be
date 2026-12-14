using System;
using Crowd.Admin.Api.Entities;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Admin.Api.Persistence
{
    /// <summary>DbContext cua admin-svc, noi toi admin_db (cong 5411).</summary>
    public sealed class AdminDbContext : DbContext
    {
        public AdminDbContext(DbContextOptions<AdminDbContext> options)
            : base(options)
        {
        }

        public DbSet<Setting> Settings => Set<Setting>();

        public DbSet<SettingHistory> SettingHistory => Set<SettingHistory>();

        public DbSet<Announcement> Announcements => Set<Announcement>();

        public DbSet<MauBaiToan> MauBaiToans => Set<MauBaiToan>();

        public DbSet<TheChuDe> TheChuDes => Set<TheChuDe>();

        public DbSet<DlqCanhBao> DlqCanhBaos => Set<DlqCanhBao>();

        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Setting>(b =>
            {
                b.ToTable("settings");
                b.HasKey(x => x.Key);
                b.Property(x => x.Key).HasColumnName("key").HasMaxLength(100);
                b.Property(x => x.ValueJson).HasColumnName("value").HasColumnType("jsonb").IsRequired();
                b.Property(x => x.Version).HasColumnName("version").IsRequired();
                b.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
                b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            });

            modelBuilder.Entity<SettingHistory>(b =>
            {
                b.ToTable("setting_history");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
                b.Property(x => x.Key).HasColumnName("key").HasMaxLength(100).IsRequired();
                b.Property(x => x.OldValueJson).HasColumnName("old_value").HasColumnType("jsonb");
                b.Property(x => x.NewValueJson).HasColumnName("new_value").HasColumnType("jsonb").IsRequired();
                b.Property(x => x.Version).HasColumnName("version").IsRequired();
                b.Property(x => x.ChangedBy).HasColumnName("changed_by");
                b.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
                b.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
                b.HasIndex(x => new { x.Key, x.Version }).IsUnique().HasDatabaseName("ux_setting_history_key_version");
            });

            modelBuilder.Entity<Announcement>(b =>
            {
                b.ToTable("announcements");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.Property(x => x.Title).HasColumnName("title").HasMaxLength(Announcement.DoDaiTieuDeToiDa).IsRequired();
                b.Property(x => x.Body).HasColumnName("body").HasMaxLength(Announcement.DoDaiNoiDungToiDa).IsRequired();
                b.Property(x => x.Audience).HasColumnName("audience").HasMaxLength(20).IsRequired();
                b.Property(x => x.SendEmail).HasColumnName("send_email").IsRequired();
                b.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_announcements_thoi_gian");
            });

            modelBuilder.Entity<TheChuDe>(b =>
            {
                b.ToTable("tags");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
                b.Property(x => x.Code).HasColumnName("code").HasMaxLength(Crowd.BuildingBlocks.Tags.MaThe.DoDaiToiDa).IsRequired();
                b.Property(x => x.Name).HasColumnName("name").HasMaxLength(TheChuDe.DoDaiTenToiDa).IsRequired();
                b.Property(x => x.Hidden).HasColumnName("hidden").IsRequired();
                b.Property(x => x.MergedInto).HasColumnName("merged_into").HasMaxLength(Crowd.BuildingBlocks.Tags.MaThe.DoDaiToiDa);
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
                b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
                b.HasIndex(x => new { x.Kind, x.Code }).IsUnique().HasDatabaseName("ux_tags_kind_code");
            });

            modelBuilder.Entity<MauBaiToan>(b =>
            {
                b.ToTable("workspace_templates");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.Property(x => x.Code).HasColumnName("code").HasMaxLength(MauBaiToan.DoDaiMaToiDa).IsRequired();
                b.Property(x => x.Name).HasColumnName("name").HasMaxLength(MauBaiToan.DoDaiTenToiDa).IsRequired();
                b.Property(x => x.Description).HasColumnName("description").HasMaxLength(MauBaiToan.DoDaiMoTaToiDa).IsRequired();
                b.Property(x => x.Modality).HasColumnName("modality").HasMaxLength(20).IsRequired();
                b.Property(x => x.LabelSchemaJson).HasColumnName("label_schema").HasColumnType("jsonb").IsRequired();
                b.Property(x => x.SuggestedUnitPriceVnd).HasColumnName("suggested_unit_price_vnd");
                b.Property(x => x.SuggestedRedundancy).HasColumnName("suggested_redundancy");
                b.Property(x => x.Active).HasColumnName("active").IsRequired();
                b.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken().IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
                b.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
                b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_workspace_templates_code");
                b.HasIndex(x => new { x.Active, x.Modality }).HasDatabaseName("ix_workspace_templates_loai");
            });

            modelBuilder.Entity<DlqCanhBao>(b =>
            {
                b.ToTable("dlq_alert_state");
                b.HasKey(x => x.Queue);
                b.Property(x => x.Queue).HasColumnName("queue").HasMaxLength(300);
                b.Property(x => x.AlertedAt).HasColumnName("alerted_at").IsRequired();
                b.Property(x => x.Depth).HasColumnName("depth").IsRequired();
            });

            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }
    }
}
