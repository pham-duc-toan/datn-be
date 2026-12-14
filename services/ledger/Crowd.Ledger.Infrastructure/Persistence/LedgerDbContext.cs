using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.ChiTieu;
using Crowd.Ledger.Domain.DoiSoat;
using Crowd.Ledger.Domain.Earnings;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.GateClicks;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Infrastructure.Persistence
{
    /// <summary>
    /// DbContext cua ledger-svc, noi toi ledger_db (cong 5405) — database DUY NHAT
    /// cham vao so du (docs 3.3).
    /// </summary>
    public sealed class LedgerDbContext : DbContext
    {
        public LedgerDbContext(DbContextOptions<LedgerDbContext> options)
            : base(options)
        {
        }

        public DbSet<Account> Accounts => Set<Account>();

        public DbSet<Transfer> Transfers => Set<Transfer>();

        public DbSet<GateClick> GateClicks => Set<GateClick>();

        public DbSet<Earning> Earnings => Set<Earning>();

        public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();

        public DbSet<ProjectEscrow> Escrows => Set<ProjectEscrow>();

        public DbSet<CanhBaoDoiSoat> CanhBaoDoiSoats => Set<CanhBaoDoiSoat>();

        public DbSet<YeuCauDoiSoat> YeuCauDoiSoats => Set<YeuCauDoiSoat>();


        public DbSet<ChiTieuNgay> ChiTieuNgays => Set<ChiTieuNgay>();

        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Account>(b =>
            {
                b.ToTable("accounts");
                b.Property(x => x.Code).HasColumnName("code").HasMaxLength(120);
                b.HasKey(x => x.Code);
                b.Property(x => x.Balance).HasColumnName("balance").IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

                // Doi soat (3.48): ky quy con tien cua du an da dong — index rieng phan, chi chua vai dong.
                b.HasIndex(x => x.Code).HasFilter("code LIKE 'escrow:%' AND balance <> 0").HasDatabaseName("ix_accounts_ky_quy_con_tien");
            });

            modelBuilder.Entity<Transfer>(b =>
            {
                // Mot hang = mot lan chuyen tien. So tien luon duong, nguon khac dich: ghi kep nam
                // ngay trong rang buoc cua hang, database tu chan hang sai.
                b.ToTable("transfers", t =>
                {
                    t.HasCheckConstraint("ck_transfers_amount_duong", "amount > 0");
                    t.HasCheckConstraint("ck_transfers_khac_tai_khoan", "from_account <> to_account");
                });
                b.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
                b.HasKey(x => x.Id);
                b.Property(x => x.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(40).IsRequired();
                b.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(120).IsRequired();
                b.Property(x => x.FromAccount).HasColumnName("from_account").HasMaxLength(120).IsRequired();
                b.Property(x => x.ToAccount).HasColumnName("to_account").HasMaxLength(120).IsRequired();
                b.Property(x => x.Amount).HasColumnName("amount").IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

                // VD-M-02 lop 2: cung mot su viec chi ghi so MOT lan. Tien to (type, reference) cua
                // index nay cung la cho LedgerWriter kiem "da ghi chua".
                b.HasIndex(x => new { x.Type, x.Reference, x.FromAccount, x.ToAccount }).IsUnique().HasDatabaseName("ux_transfers_su_viec");

                // Lich su / so du mot tai khoan: hang chuyen RA va hang chuyen VAO.
                b.HasIndex(x => new { x.FromAccount, x.Id }).HasDatabaseName("ix_transfers_from");
                b.HasIndex(x => new { x.ToAccount, x.Id }).HasDatabaseName("ix_transfers_to");

                // Doi soat (3.48): chep sang ClickHouse va khep ngay doc theo khoang thoi gian (keyset created_at, id).
                b.HasIndex(x => new { x.CreatedAt, x.Id }).HasDatabaseName("ix_transfers_created_at");
            });

            // Khoan thu (kien truc 3.52): chi muc nghiep vu cua lan chuyen vao vi kha dung — khong treo, khong trang thai.
            modelBuilder.Entity<Earning>(b =>
            {
                b.ToTable("earnings");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.SourceId).HasColumnName("source_id").IsRequired();
                b.Property(x => x.LabelerId).HasColumnName("labeler_id").IsRequired();
                b.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.EarnedAt).HasColumnName("earned_at").IsRequired();
                b.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.LinkId).HasColumnName("link_id");
                b.HasIndex(x => new { x.SourceId, x.Kind }).IsUnique().HasDatabaseName("ux_earnings_source");

                // Dem bai da tra thuong cua du an (so suat) — moi lan tra thuong deu dem, khong quet ca bang.
                b.HasIndex(x => new { x.ProjectId, x.Kind }).HasDatabaseName("ix_earnings_du_an");

                // Thong ke thu nhap theo nguoi nhan + khoang thoi gian (FL-11), tong da kiem qua cong link (hoa hong).
                b.HasIndex(x => new { x.LabelerId, x.EarnedAt }).HasDatabaseName("ix_earnings_thu_nhap");
            });

            modelBuilder.Entity<Withdrawal>(b =>
            {
                b.ToTable("withdrawals");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.LabelerId).HasColumnName("labeler_id").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.BankAccount).HasColumnName("bank_account").HasMaxLength(100).IsRequired();
                b.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(Withdrawal.DoDaiKhoaToiDa).IsRequired();
                b.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.CompletedAt).HasColumnName("completed_at");
                b.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(Withdrawal.DoDaiLyDoToiDa);
                b.Property(x => x.ReviewedBy).HasColumnName("reviewed_by");
                b.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
                b.Property(x => x.PayoutOverdueNotifiedAt).HasColumnName("payout_overdue_notified_at");
                b.Ignore(x => x.DuyetLuc);
                b.Property<uint>("RowVersion").IsRowVersion();
                b.HasIndex(x => new { x.LabelerId, x.IdempotencyKey }).IsUnique().HasDatabaseName("ux_withdrawals_idempotency");
                b.HasIndex(x => x.CreatedAt).HasFilter("state = 'PendingApproval'").HasDatabaseName("ix_withdrawals_cho_duyet");

                // Doi soat (3.48): lenh rut da duyet, tien dang tren duong (payout:in_flight) — dem lenh treo qua han.
                b.HasIndex(x => x.CreatedAt, "ix_withdrawals_dang_chi").HasFilter("state = 'Requested'");

                // C17: lenh da duyet CHUA bao admin — vong quet chi doc dung nhung lenh can bao (moi lenh mot lan), khong
                // phai di qua cac lenh da bao.
                b.HasIndex(x => x.CreatedAt, "ix_withdrawals_cho_bao_qua_han")
                    .HasFilter("state = 'Requested' AND payout_overdue_notified_at IS NULL");
            });

            // C12: lan canh bao ky thuat cuoi cua tung loi doi soat — chong bao trung ben, nhac toi da mot lan moi ngay.
            modelBuilder.Entity<CanhBaoDoiSoat>(b =>
            {
                b.ToTable("reconciliation_alerts");
                b.HasKey(x => x.Key);
                b.Property(x => x.Key).HasColumnName("key").HasMaxLength(CanhBaoDoiSoat.DoDaiKhoaToiDa).ValueGeneratedNever();
                b.Property(x => x.LastAlertAt).HasColumnName("last_alert_at").IsRequired();
                b.Property(x => x.AlertCount).HasColumnName("alert_count").IsRequired();
            });

            // Admin bam "doi chieu toan bo": yeu cau luu ben de ban nao lay duoc khoa job cung thay (nhieu ban ledger).
            modelBuilder.Entity<YeuCauDoiSoat>(b =>
            {
                b.ToTable("reconcile_requests");
                b.HasKey(x => x.Kind);
                b.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(YeuCauDoiSoat.DoDaiLoaiToiDa).ValueGeneratedNever();
                b.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();
            });

            modelBuilder.Entity<ProjectEscrow>(b =>
            {
                b.ToTable("project_escrows");
                b.Property(x => x.ProjectId).HasColumnName("project_id").ValueGeneratedNever();

                // Ky quy theo (du an, lan gui duyet): du an bi tu choi / rut ve Nhap roi gui lai thi ky quy lan moi.
                b.Property(x => x.SubmissionRound).HasColumnName("submission_round").ValueGeneratedNever();
                b.HasKey(x => new { x.ProjectId, x.SubmissionRound });
                b.Ignore(x => x.DangHieuLuc);
                b.Property(x => x.OwnerId).HasColumnName("owner_id").IsRequired();
                b.Property(x => x.ReservedVnd).HasColumnName("reserved_vnd").IsRequired();
                b.Property(x => x.Slots).HasColumnName("slots").IsRequired();
                b.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.ReservedAt).HasColumnName("reserved_at").IsRequired();
                b.Property(x => x.ClosedAt).HasColumnName("closed_at");
                b.Property(x => x.ExpectedPaidAttempts).HasColumnName("expected_paid_attempts");
                b.Property(x => x.ClosingIsCancel).HasColumnName("closing_is_cancel").IsRequired();
                b.Property(x => x.RewardVnd).HasColumnName("reward_vnd").IsRequired();
                b.Property(x => x.PlatformFeeVnd).HasColumnName("platform_fee_vnd").IsRequired();
                b.Property(x => x.AllowLinkGateway).HasColumnName("allow_link_gateway").IsRequired();
                b.Property(x => x.GateBudgetVnd).HasColumnName("gate_budget_vnd").IsRequired();
                b.Ignore(x => x.DaCoDieuKhoan);
                b.Property(x => x.GateSpentVnd).HasColumnName("gate_spent_vnd").IsRequired();
                b.HasIndex(x => x.OwnerId).HasDatabaseName("ix_project_escrows_owner");

                // CHI MOT ky quy dang hieu luc moi du an (State khac Returned): bat dung cho hai yeu cau ky quy lan khac nhau cua
                // cung du an giu tien chong len nhau, va la chi muc cho moi cho tra ky quy "theo du an" (khoa, tra thuong...).
                b.HasIndex(x => x.ProjectId).IsUnique().HasFilter("state <> 'Returned'").HasDatabaseName("ux_project_escrows_dang_giu");
            });

            modelBuilder.Entity<GateClick>(b =>
            {
                b.ToTable("gate_clicks");
                b.HasKey(x => x.ClickId);
                b.Property(x => x.ClickId).HasColumnName("click_id").ValueGeneratedNever();
                b.Property(x => x.LinkId).HasColumnName("link_id").IsRequired();
                b.Property(x => x.SharerId).HasColumnName("sharer_id").IsRequired();
                b.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
                b.Property(x => x.SharerAmountVnd).HasColumnName("sharer_amount_vnd").IsRequired();
                b.Property(x => x.PlatformAmountVnd).HasColumnName("platform_amount_vnd").IsRequired();
                b.Property(x => x.ValidatedAt).HasColumnName("validated_at").IsRequired();
                b.Property(x => x.ReceivedAt).HasColumnName("received_at").IsRequired();
                b.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.BatchId).HasColumnName("batch_id");
                b.Property(x => x.SettledAt).HasColumnName("settled_at");
                b.Ignore(x => x.TongVnd);
                b.HasIndex(x => x.ReceivedAt).HasFilter("state = 'Queued'").HasDatabaseName("ix_gate_clicks_cho_gop");
            });

            // Thong ke chi tieu cua nguoi thue (C30): tong hop theo (nguoi thue, ngay VN, du an), cong TRONG cung transaction ghi so
            // (LedgerWriter.GhiAsync) — man thong ke doc bang nay, khong quet so cai. Khoa chinh bat dau bang (business_id, day) nen
            // vua la chi muc cho moi truy van "nguoi thue + khoang ngay".
            modelBuilder.Entity<ChiTieuNgay>(b =>
            {
                b.ToTable("business_spending_daily");
                b.Property(x => x.BusinessId).HasColumnName("business_id").ValueGeneratedNever();
                b.Property(x => x.Day).HasColumnName("day").ValueGeneratedNever();
                b.Property(x => x.ProjectId).HasColumnName("project_id").ValueGeneratedNever();
                b.HasKey(x => new { x.BusinessId, x.Day, x.ProjectId });
                b.Property(x => x.DepositedVnd).HasColumnName("deposited_vnd").IsRequired();
                b.Property(x => x.ReservedVnd).HasColumnName("reserved_vnd").IsRequired();
                b.Property(x => x.RewardPaidVnd).HasColumnName("reward_paid_vnd").IsRequired();
                b.Property(x => x.GatePaidVnd).HasColumnName("gate_paid_vnd").IsRequired();
                b.Property(x => x.PlatformFeeVnd).HasColumnName("platform_fee_vnd").IsRequired();
                b.Property(x => x.RefundedVnd).HasColumnName("refunded_vnd").IsRequired();

                // Bang du an cua mot nguoi thue trong khoang ngay: loc theo du an, nhom theo du an.
                b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.Day }).HasDatabaseName("ix_business_spending_daily_du_an");
            });

            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }
    }
}
