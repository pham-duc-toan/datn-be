using System;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Jobs;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Project.Domain.Annotations;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.EntranceTests;
using Crowd.Project.Domain.Gold;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Domain.Reports;
using Crowd.Project.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Infrastructure.Persistence
{
    /// <summary>DbContext cua project-svc, noi toi project_db (cong 5402).</summary>
    public sealed class ProjectDbContext : DbContext
    {
        public ProjectDbContext(DbContextOptions<ProjectDbContext> options)
            : base(options)
        {
        }

        public DbSet<LabelingProject> Projects => Set<LabelingProject>();

        public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();


        public DbSet<Sample> Samples => Set<Sample>();

        public DbSet<GoldItem> GoldItems => Set<GoldItem>();

        public DbSet<EntranceAttempt> EntranceAttempts => Set<EntranceAttempt>();

        public DbSet<InviteCode> InviteCodes => Set<InviteCode>();

        public DbSet<JoinRequest> JoinRequests => Set<JoinRequest>();

        public DbSet<ProjectConsent> ProjectConsents => Set<ProjectConsent>();

        public DbSet<ProjectInvitation> ProjectInvitations => Set<ProjectInvitation>();

        public DbSet<OwnerLabelerEntry> OwnerLabelerEntries => Set<OwnerLabelerEntry>();

        public DbSet<LabelerRating> LabelerRatings => Set<LabelerRating>();

        // ---- Lam bai va nhan (truoc la task-svc, annotation-svc) ----

        public DbSet<CollectionRound> CollectionRounds => Set<CollectionRound>();

        public DbSet<Attempt> Attempts => Set<Attempt>();


        public DbSet<SampleReport> SampleReports => Set<SampleReport>();


        public DbSet<LabelAnnotation> Annotations => Set<LabelAnnotation>();

        public DbSet<KetQuaMauDem> SampleResults => Set<KetQuaMauDem>();

        public DbSet<SampleOverride> SampleOverrides => Set<SampleOverride>();

        /// <summary>So file bi bo qua vi trung noi dung cua tung du an (chi cong don; cap nhat bang SQL upsert).</summary>
        public DbSet<DemFileTrung> DuplicateCounters => Set<DemFileTrung>();

        // ---- Viec chay nen cua nguoi thue (3.41, bang chung 3.46) ----

        /// <summary>Viec chay nen (tao file ket qua, giai nen ZIP) — kien truc 3.46.</summary>
        public DbSet<BackgroundJob> Jobs => Set<BackgroundJob>();

        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.ApplyConfiguration(new LabelingProjectConfiguration());
            modelBuilder.ApplyConfiguration(new ProjectMemberConfiguration());
            modelBuilder.ApplyConfiguration(new SampleConfiguration());
            modelBuilder.ApplyConfiguration(new DemFileTrungConfiguration());
            modelBuilder.ApplyConfiguration(new GoldItemConfiguration());
            modelBuilder.ApplyConfiguration(new EntranceAttemptConfiguration());
            modelBuilder.ApplyConfiguration(new InviteCodeConfiguration());
            modelBuilder.ApplyConfiguration(new JoinRequestConfiguration());
            modelBuilder.ApplyConfiguration(new ProjectConsentConfiguration());
            modelBuilder.ApplyConfiguration(new ProjectInvitationConfiguration());
            modelBuilder.ApplyConfiguration(new OwnerLabelerEntryConfiguration());
            modelBuilder.ApplyConfiguration(new LabelerRatingConfiguration());
            modelBuilder.ApplyConfiguration(new CollectionRoundConfiguration());
            modelBuilder.ApplyConfiguration(new AttemptConfiguration());
            modelBuilder.ApplyConfiguration(new SampleReportConfiguration());
            modelBuilder.ApplyConfiguration(new LabelAnnotationConfiguration());
            modelBuilder.ApplyConfiguration(new SampleResultCacheConfiguration());
            modelBuilder.ApplyConfiguration(new SampleOverrideConfiguration());
            modelBuilder.ApplyConfiguration(new BackgroundJobConfiguration());
            modelBuilder.ApplyConfiguration(new ViecNenRiengConfiguration());

            // Ha tang dung chung: outbox (gui event) + processed_events (nhan event).
            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }
    }
}
