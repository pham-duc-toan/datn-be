using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Crowd.BuildingBlocks.Persistence.Idempotency;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Holds;
using Crowd.Ledger.Domain.Invoices;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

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

        public DbSet<FundsHold> Holds => Set<FundsHold>();

        public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();

        public DbSet<ProjectEscrow> Escrows => Set<ProjectEscrow>();



        public DbSet<Invoice> Invoices => Set<Invoice>();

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

            modelBuilder.Entity<FundsHold>(b =>
            {
                b.ToTable("holds");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.SourceId).HasColumnName("source_id").IsRequired();
                b.Property(x => x.LabelerId).HasColumnName("labeler_id").IsRequired();
                b.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.HeldAt).HasColumnName("held_at").IsRequired();
                b.Property(x => x.ReleaseAt).HasColumnName("release_at").IsRequired();
                b.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.ReleasedAt).HasColumnName("released_at");
                b.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.LinkId).HasColumnName("link_id");
                b.HasIndex(x => new { x.SourceId, x.Kind }).IsUnique().HasDatabaseName("ux_holds_source");
                b.HasIndex(x => x.LinkId).HasFilter("link_id IS NOT NULL AND state = 'Held'").HasDatabaseName("ix_holds_link_dang_treo");
                b.HasIndex(x => x.ReleaseAt).HasFilter("state = 'Held'").HasDatabaseName("ix_holds_den_han");

                // Thong ke thu nhap theo nguoi nhan + khoang thoi gian (FL-11).
                b.HasIndex(x => new { x.LabelerId, x.HeldAt }).HasDatabaseName("ix_holds_thu_nhap");
            });

            modelBuilder.Entity<Withdrawal>(b =>
            {
                b.ToTable("withdrawals");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.LabelerId).HasColumnName("labeler_id").IsRequired();
                b.Property(x => x.AmountVnd).HasColumnName("amount_vnd").IsRequired();
                b.Property(x => x.TaxVnd).HasColumnName("tax_vnd").IsRequired();
                b.Property(x => x.NetVnd).HasColumnName("net_vnd").IsRequired();
                b.Property(x => x.BankAccount).HasColumnName("bank_account").HasMaxLength(100).IsRequired();
                b.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(Withdrawal.DoDaiKhoaToiDa).IsRequired();
                b.Property(x => x.State).HasColumnName("state").HasConversion<string>().HasMaxLength(20).IsRequired();
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.CompletedAt).HasColumnName("completed_at");
                b.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(Withdrawal.DoDaiLyDoToiDa);
                b.Property(x => x.ReviewedBy).HasColumnName("reviewed_by");
                b.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
                b.Property<uint>("RowVersion").IsRowVersion();
                b.HasIndex(x => new { x.LabelerId, x.IdempotencyKey }).IsUnique().HasDatabaseName("ux_withdrawals_idempotency");
                b.HasIndex(x => x.CreatedAt).HasFilter("state = 'PendingApproval'").HasDatabaseName("ix_withdrawals_cho_duyet");

                // Doi soat (3.48): lenh rut da duyet, tien dang tren duong (payout:in_flight) — quet lenh treo qua han.
                b.HasIndex(x => x.CreatedAt, "ix_withdrawals_dang_chi").HasFilter("state = 'Requested'");
            });

            modelBuilder.Entity<ProjectEscrow>(b =>
            {
                b.ToTable("project_escrows");
                b.Property(x => x.ProjectId).HasColumnName("project_id").ValueGeneratedNever();
                b.HasKey(x => x.ProjectId);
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

            // Hoa don GTGT (FB-05): dong hang + bang ke chi ho luu jsonb (chup luc xuat, khong sua).
            modelBuilder.Entity<Invoice>(b =>
            {
                b.ToTable("invoices");
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.HasKey(x => x.Id);
                b.Property(x => x.BusinessId).HasColumnName("business_id").IsRequired();
                b.Property(x => x.Period).HasColumnName("period").HasMaxLength(7).IsRequired();
                b.Property(x => x.Serial).HasColumnName("serial").HasMaxLength(20).IsRequired();
                b.Property(x => x.Number).HasColumnName("number").IsRequired();
                b.Property(x => x.IssuedAt).HasColumnName("issued_at").IsRequired();
                b.Property(x => x.BuyerName).HasColumnName("buyer_name").HasMaxLength(200).IsRequired();
                b.Property(x => x.BuyerTaxCode).HasColumnName("buyer_tax_code").HasMaxLength(20).IsRequired();
                b.Property(x => x.BuyerAddress).HasColumnName("buyer_address").HasMaxLength(300).IsRequired();
                b.Property(x => x.BuyerEmail).HasColumnName("buyer_email").HasMaxLength(320).IsRequired();
                b.Property(x => x.SellerName).HasColumnName("seller_name").HasMaxLength(200).IsRequired();
                b.Property(x => x.SellerTaxCode).HasColumnName("seller_tax_code").HasMaxLength(20).IsRequired();
                b.Property(x => x.SellerAddress).HasColumnName("seller_address").HasMaxLength(300).IsRequired();
                b.Property(x => x.VatPercent).HasColumnName("vat_percent").IsRequired();
                b.Property(x => x.TotalNetVnd).HasColumnName("total_net_vnd").IsRequired();
                b.Property(x => x.TotalVatVnd).HasColumnName("total_vat_vnd").IsRequired();
                b.Property(x => x.TotalVnd).HasColumnName("total_vnd").IsRequired();
                b.Property(x => x.AmountInWords).HasColumnName("amount_in_words").HasMaxLength(500).IsRequired();
                b.Property(x => x.PassThroughVnd).HasColumnName("pass_through_vnd").IsRequired();
                b.Ignore(x => x.Items);
                b.Ignore(x => x.PassThrough);
                b.Ignore(x => x.SoHienThi);
                b.Property<List<InvoiceItem>>("_items").HasColumnName("items").HasColumnType("jsonb")
                    .HasConversion(JsonDanhSach<InvoiceItem>(), SoSanhDanhSach<InvoiceItem>()).IsRequired();
                b.Property<List<PassThroughItem>>("_passThrough").HasColumnName("pass_through").HasColumnType("jsonb")
                    .HasConversion(JsonDanhSach<PassThroughItem>(), SoSanhDanhSach<PassThroughItem>()).IsRequired();

                b.HasIndex(x => new { x.BusinessId, x.Period }).IsUnique().HasDatabaseName("ux_invoices_business_period");
                b.HasIndex(x => new { x.Serial, x.Number }).IsUnique().HasDatabaseName("ux_invoices_so");
                b.HasIndex(x => x.Period).HasDatabaseName("ix_invoices_period");
            });

            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
            modelBuilder.ApplyConfiguration(new ProcessedEventConfiguration());
        }

        private static readonly JsonSerializerOptions JsonCot = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private static Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<T>, string> JsonDanhSach<T>()
        {
            return new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<T>, string>(
                v => JsonSerializer.Serialize(v, JsonCot),
                s => JsonSerializer.Deserialize<List<T>>(s, JsonCot) ?? new List<T>());
        }

        private static ValueComparer<List<T>> SoSanhDanhSach<T>()
        {
            // Hoa don khong sua sau khi xuat: so sanh theo chuoi JSON la du.
            return new ValueComparer<List<T>>(
                (a, b) => JsonSerializer.Serialize(a, JsonCot) == JsonSerializer.Serialize(b, JsonCot),
                v => JsonSerializer.Serialize(v, JsonCot).GetHashCode(StringComparison.Ordinal),
                v => JsonSerializer.Deserialize<List<T>>(JsonSerializer.Serialize(v, JsonCot), JsonCot) ?? new List<T>());
        }
    }
}
