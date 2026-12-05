using System;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Domain.Payouts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Crowd.Payment.Infrastructure.Persistence
{
    /// <summary>DbContext cua payment-svc, noi toi payment_db (cong 5406).</summary>
    public sealed class PaymentDbContext : DbContext
    {
        public PaymentDbContext(DbContextOptions<PaymentDbContext> options)
            : base(options)
        {
        }

        public DbSet<PaymentIntent> Intents => Set<PaymentIntent>();

        public DbSet<Payout> Payouts => Set<Payout>();

        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

        /// <summary>So cua CONG GIA LAP (sandbox) — dong vai he thong cua cong (kien truc 3.48).</summary>
        public DbSet<GiaoDichCongGiaLap> GiaoDichCongGiaLap => Set<GiaoDichCongGiaLap>();

        /// <summary>Ket qua doi soat voi cong theo ngay (kien truc 3.48).</summary>
        public DbSet<DoiSoatCongNgay> DoiSoatCong => Set<DoiSoatCongNgay>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<PaymentIntent>(b =>
            {
                b.ToTable("payment_intents");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.BusinessId).HasColumnName("business_id").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(20).IsRequired();
                b.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(100).IsRequired();
                b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.ProviderTxnId).HasColumnName("provider_txn_id").HasMaxLength(100);
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.CompletedAt).HasColumnName("completed_at");
                b.Property(x => x.TransferCode).HasColumnName("transfer_code").HasMaxLength(20);
                b.Property(x => x.TransferredAt).HasColumnName("transferred_at");
                b.Property(x => x.ReviewedBy).HasColumnName("reviewed_by");
                b.Property(x => x.RejectReason).HasColumnName("reject_reason").HasMaxLength(PaymentIntent.DoDaiLyDoToiDa);
                b.Property(x => x.CheckoutUrl).HasColumnName("checkout_url").HasMaxLength(2000);
                b.Property(x => x.FailureCode).HasColumnName("failure_code").HasMaxLength(50);
                b.Property(x => x.LastCheckedAt).HasColumnName("last_checked_at");
                b.Property<uint>("RowVersion").IsRowVersion();

                // Doi soat lenh nap qua cong con treo (VD-M-09): chi quet dong Pending.
                b.HasIndex(x => x.CreatedAt, "ix_intents_doi_soat").HasFilter("status = 'Pending' AND provider <> 'manual_transfer'");

                b.HasIndex(x => new { x.BusinessId, x.IdempotencyKey }).IsUnique().HasDatabaseName("ux_intents_idempotency");
                b.HasIndex(x => x.TransferCode).IsUnique().HasFilter("transfer_code IS NOT NULL").HasDatabaseName("ux_intents_transfer_code");
                b.HasIndex(x => x.CreatedAt, "ix_intents_cho_duyet").HasFilter("status = 'AwaitingApproval'");

                // Doi soat voi cong (3.48): lenh nap thanh cong trong mot ngay.
                b.HasIndex(x => x.CompletedAt, "ix_intents_thanh_cong").HasFilter("status = 'Succeeded'");

                // Webhook den 3 lan chi ghi MOT lan (docs 3.3).
                b.HasIndex(x => new { x.Provider, x.ProviderTxnId })
                    .IsUnique()
                    .HasFilter("provider_txn_id IS NOT NULL")
                    .HasDatabaseName("ux_intents_provider_txn");
            });

            modelBuilder.Entity<Payout>(b =>
            {
                b.ToTable("payouts");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.LabelerId).HasColumnName("labeler_id").IsRequired();
                b.Property(x => x.NetVnd).HasColumnName("net_vnd").IsRequired();
                b.Property(x => x.BankAccount).HasColumnName("bank_account").HasMaxLength(100).IsRequired();
                b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
                b.Property(x => x.ProviderTxnId).HasColumnName("provider_txn_id").HasMaxLength(100);
                b.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(500);
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.SentAt).HasColumnName("sent_at");
                b.Property(x => x.CompletedAt).HasColumnName("completed_at");
                b.HasIndex(x => x.Status).HasFilter("status IN ('Requested','Sending')").HasDatabaseName("ix_payouts_dang_xu_ly");

                // Doi soat voi cong (3.48): lenh chi thanh cong trong mot ngay.
                b.HasIndex(x => x.CompletedAt, "ix_payouts_thanh_cong").HasFilter("status = 'Succeeded'");
            });

            modelBuilder.Entity<GiaoDichCongGiaLap>(b =>
            {
                b.ToTable("sandbox_gateway_txns");
                b.Property(x => x.ProviderTxnId).HasColumnName("provider_txn_id").HasMaxLength(100);
                b.HasKey(x => x.ProviderTxnId);
                b.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(10).IsRequired();
                b.Property(x => x.Reference).HasColumnName("reference").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();
                b.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_sandbox_gateway_txns_luc");
                b.HasIndex(x => x.Reference).HasDatabaseName("ix_sandbox_gateway_txns_ref");
            });

            modelBuilder.Entity<DoiSoatCongNgay>(b =>
            {
                b.ToTable("gateway_reconciliations");
                b.Property(x => x.Day).HasColumnName("day");
                b.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(20);
                b.HasKey(x => new { x.Day, x.Provider });
                b.Property(x => x.GatewayStatus).HasColumnName("gateway_status").HasMaxLength(20).IsRequired();
                b.Property(x => x.LedgerStatus).HasColumnName("ledger_status").HasMaxLength(20).IsRequired();
                b.Property(x => x.GatewayCount).HasColumnName("gateway_count").IsRequired();
                b.Property(x => x.GatewayTotalVnd).HasColumnName("gateway_total_vnd").IsRequired();
                b.Property(x => x.SystemCount).HasColumnName("system_count").IsRequired();
                b.Property(x => x.SystemTotalVnd).HasColumnName("system_total_vnd").IsRequired();
                b.Property(x => x.LedgerCount).HasColumnName("ledger_count").IsRequired();
                b.Property(x => x.LedgerTotalVnd).HasColumnName("ledger_total_vnd").IsRequired();
                b.Property(x => x.MismatchCount).HasColumnName("mismatch_count").IsRequired();
                b.Property(x => x.Summary).HasColumnName("summary").HasMaxLength(1000).IsRequired();
                b.Property(x => x.Detail).HasColumnName("detail").HasColumnType("jsonb").IsRequired();
                b.Property(x => x.CheckedAt).HasColumnName("checked_at").IsRequired();
            });

            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }
    }

    /// <summary>CHI phuc vu `dotnet ef` sinh migration.</summary>
    public sealed class PaymentDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
    {
        public PaymentDbContext CreateDbContext(string[] args)
        {
            string? tuBienMoiTruong = Environment.GetEnvironmentVariable("PAYMENT_DB");
            string chuoiKetNoi;
            if (string.IsNullOrWhiteSpace(tuBienMoiTruong))
            {
                chuoiKetNoi = "Host=localhost;Port=5406;Database=payment_db;Username=payment_user;Password=dev_payment_pw";
            }
            else
            {
                chuoiKetNoi = tuBienMoiTruong;
            }

            DbContextOptionsBuilder<PaymentDbContext> builder = new DbContextOptionsBuilder<PaymentDbContext>();
            builder.UseNpgsql(chuoiKetNoi);
            return new PaymentDbContext(builder.Options);
        }
    }
}
