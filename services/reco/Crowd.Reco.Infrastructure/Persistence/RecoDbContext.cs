using System;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Crowd.Reco.Infrastructure.Persistence
{
    /// <summary>
    /// Ho so so thich GOC cua MOT labeler — mot dong moi nguoi (Q5-B, G9). counters = HoSoNhiPhan (10 byte moi the da
    /// cham), a / b la so THO da quen toi updated_at; lan cong sau quen tiep ca ho so roi moi cong (BoDemStore).
    /// Redis aff:{userId} chi la ban doc nhanh, mat thi nap lai tu day.
    /// </summary>
    public sealed class LabelerProfile
    {
        public Guid UserId { get; set; }

        public byte[] Counters { get; set; } = Array.Empty<byte>();

        public DateTimeOffset UpdatedAt { get; set; }

        public int Version { get; set; }
    }

    /// <summary>
    /// Tu dien the: (loai, ma) → chi so uint16 dung trong ho so. CHI THEM. Admin gop the: merged_into tro sang the dich —
    /// luc doc, bo dem the cu cong vao the dich; lan ghi ke tiep cua nguoi do luu luon ban da gop.
    /// </summary>
    public sealed class TagDictionaryEntry
    {
        public int Idx { get; set; }

        public string Kind { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public int? MergedInto { get; set; }
    }

    /// <summary>Labeler bam "Khong quan tam" tren the cho — du an do khong bao gio goi y lai cho nguoi nay.</summary>
    public sealed class HiddenProject
    {
        public Guid UserId { get; set; }

        public Guid ProjectId { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>
    /// Labeler THICH (tim) du an de lam sau (kien truc 3.40). reminded_at: da nhac "sap het han" (moi cap MOT lan); bo
    /// thich roi thich lai = dong moi nen co the nhac lai.
    /// </summary>
    public sealed class LikedProject
    {
        public Guid UserId { get; set; }

        public Guid ProjectId { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset? RemindedAt { get; set; }
    }

    /// <summary>Lich su mo hinh reco-svc da nap (production / candidate) — doi chieu A/B, truy vet.</summary>
    public sealed class ModelVersion
    {
        public string Version { get; set; } = string.Empty;

        /// <summary>formula | logistic | lightgbm</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>production | candidate</summary>
        public string Slot { get; set; } = string.Empty;

        public string FileKey { get; set; } = string.Empty;

        public DateTimeOffset LoadedAt { get; set; }
    }

    /// <summary>
    /// reco_db — DB rieng cua reco-svc (kien truc 3.39). KHONG co bang sao du lieu du an: du an doc thang view
    /// v_reco_* cua project-svc (role reco_reader), nap RAM moi 30 giay.
    /// </summary>
    public sealed class RecoDbContext : DbContext
    {
        public RecoDbContext(DbContextOptions<RecoDbContext> options)
            : base(options)
        {
        }

        public DbSet<LabelerProfile> Profiles => Set<LabelerProfile>();

        public DbSet<TagDictionaryEntry> TagDictionary => Set<TagDictionaryEntry>();

        public DbSet<HiddenProject> HiddenProjects => Set<HiddenProject>();

        public DbSet<ModelVersion> ModelVersions => Set<ModelVersion>();

        public DbSet<LikedProject> LikedProjects => Set<LikedProject>();

        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<LabelerProfile>(b =>
            {
                b.ToTable("labeler_profile");
                b.HasKey(x => x.UserId);
                b.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
                b.Property(x => x.Counters).HasColumnName("counters").IsRequired();
                b.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
                b.Property(x => x.Version).HasColumnName("version").IsRequired();
            });

            modelBuilder.Entity<TagDictionaryEntry>(b =>
            {
                b.ToTable("tag_dictionary", t => t.HasCheckConstraint("ck_tag_dictionary_uint16", "idx BETWEEN 1 AND 65535"));
                b.HasKey(x => x.Idx);
                b.Property(x => x.Idx).HasColumnName("idx").UseIdentityAlwaysColumn();
                b.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
                b.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
                b.Property(x => x.MergedInto).HasColumnName("merged_into");
                b.HasIndex(x => new { x.Kind, x.Code }).IsUnique().HasDatabaseName("ux_tag_dictionary_kind_code");
            });

            modelBuilder.Entity<HiddenProject>(b =>
            {
                b.ToTable("hidden_projects");
                b.HasKey(x => new { x.UserId, x.ProjectId });
                b.Property(x => x.UserId).HasColumnName("user_id");
                b.Property(x => x.ProjectId).HasColumnName("project_id");
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            });

            modelBuilder.Entity<LikedProject>(b =>
            {
                b.ToTable("liked_projects");
                b.HasKey(x => new { x.UserId, x.ProjectId });
                b.Property(x => x.UserId).HasColumnName("user_id");
                b.Property(x => x.ProjectId).HasColumnName("project_id");
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.RemindedAt).HasColumnName("reminded_at");

                // Worker nhac han quet cac dong CHUA nhac.
                b.HasIndex(x => x.ProjectId).HasDatabaseName("ix_liked_projects_chua_nhac").HasFilter("reminded_at IS NULL");
            });

            modelBuilder.Entity<ModelVersion>(b =>
            {
                b.ToTable("model_versions");
                b.HasKey(x => new { x.Version, x.Slot });
                b.Property(x => x.Version).HasColumnName("version").HasMaxLength(100);
                b.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
                b.Property(x => x.Slot).HasColumnName("slot").HasMaxLength(20);
                b.Property(x => x.FileKey).HasColumnName("file_key").HasMaxLength(300).IsRequired();
                b.Property(x => x.LoadedAt).HasColumnName("loaded_at").IsRequired();
            });

            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }
    }

    public sealed class RecoDbContextFactory : IDesignTimeDbContextFactory<RecoDbContext>
    {
        public RecoDbContext CreateDbContext(string[] args)
        {
            DbContextOptionsBuilder<RecoDbContext> b = new DbContextOptionsBuilder<RecoDbContext>();
            b.UseNpgsql("Host=localhost;Port=5412;Database=reco_db;Username=reco_user;Password=dev_reco_pw");
            return new RecoDbContext(b.Options);
        }
    }
}
