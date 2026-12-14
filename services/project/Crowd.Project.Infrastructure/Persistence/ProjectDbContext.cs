using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
using Crowd.Project.Domain.Search;
using Crowd.Project.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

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

        /// <summary>Hang doi dong bo index tim kiem (kien truc 3.62). Chi de EF biet hinh dang bang; ghi / doc bang SQL (HangDoiTimKiem).</summary>
        public DbSet<MucDongBoTimKiem> SearchSyncQueue => Set<MucDongBoTimKiem>();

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
            modelBuilder.ApplyConfiguration(new MucDongBoTimKiemConfiguration());

            // Ha tang dung chung: outbox (gui event) + processed_events (nhan event).
            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }

        // ------------------------------------------------------------------ hang doi dong bo tim kiem (3.62)

        /// <summary>
        /// Id cac du an can ghi lai len index tim kiem: moi entry LabelingProject HOAC CollectionRound (dot thu bai cua du an)
        /// dang Added / Modified / Deleted. Doc TRUOC khi luu (sau khi luu moi entry deu Unchanged).
        /// </summary>
        public IReadOnlyList<Guid> DuAnCanDongBoTimKiem()
        {
            HashSet<Guid> ids = new HashSet<Guid>();
            foreach (EntityEntry<LabelingProject> e in ChangeTracker.Entries<LabelingProject>())
            {
                if (DoiDuLieu(e.State))
                {
                    ids.Add(e.Entity.Id);
                }
            }

            foreach (EntityEntry<CollectionRound> e in ChangeTracker.Entries<CollectionRound>())
            {
                if (DoiDuLieu(e.State))
                {
                    ids.Add(e.Entity.ProjectId);
                }
            }

            return ids.OrderBy(x => x).ToList();
        }

        private static bool DoiDuLieu(EntityState s)
        {
            return s == EntityState.Added || s == EntityState.Modified || s == EntityState.Deleted;
        }

        /// <summary>
        /// Moi lan luu ma co du an / dot thu bai doi, dong "du an nay can ghi lai len index" vao search_sync_queue CUNG
        /// TRANSACTION voi thay doi nghiep vu: commit thi hang doi co, rollback thi khong — khong bao gio lech. Da co transaction
        /// ngoai (IdempotencyGuard, service tu mo) thi chay trong no; chua co thi tu mo mot cai bao ca hai.
        /// </summary>
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            IReadOnlyList<Guid> ids = DuAnCanDongBoTimKiem();
            if (ids.Count == 0)
            {
                return base.SaveChanges(acceptAllChangesOnSuccess);
            }

            if (Database.CurrentTransaction != null)
            {
                int soDong = base.SaveChanges(acceptAllChangesOnSuccess);
                HangDoiTimKiem.Ghi(this, ids);
                return soDong;
            }

            using (IDbContextTransaction tx = Database.BeginTransaction())
            {
                // Chua nhan thay doi (false) cho toi khi commit xong: commit hong thi entity van o trang thai "chua luu".
                int soDong = base.SaveChanges(false);
                HangDoiTimKiem.Ghi(this, ids);
                tx.Commit();
                if (acceptAllChangesOnSuccess)
                {
                    ChangeTracker.AcceptAllChanges();
                }

                return soDong;
            }
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Guid> ids = DuAnCanDongBoTimKiem();
            if (ids.Count == 0)
            {
                return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }

            if (Database.CurrentTransaction != null)
            {
                int soDong = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
                await HangDoiTimKiem.GhiAsync(this, ids, cancellationToken);
                return soDong;
            }

            using (IDbContextTransaction tx = await Database.BeginTransactionAsync(cancellationToken))
            {
                int soDong = await base.SaveChangesAsync(false, cancellationToken);
                await HangDoiTimKiem.GhiAsync(this, ids, cancellationToken);
                await tx.CommitAsync(cancellationToken);
                if (acceptAllChangesOnSuccess)
                {
                    ChangeTracker.AcceptAllChanges();
                }

                return soDong;
            }
        }
    }
}
