using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Crowd.Project.Infrastructure.Persistence.Configurations
{
    public sealed class LabelingProjectConfiguration : IEntityTypeConfiguration<LabelingProject>
    {
        public void Configure(EntityTypeBuilder<LabelingProject> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.ToTable("projects");

            builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            builder.HasKey(x => x.Id);

            builder.Property(x => x.OwnerId).HasColumnName("owner_id").IsRequired();
            builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(CotDb.TenDuAn).IsRequired();
            builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(CotDb.MoTaDuAn).IsRequired();

            // Enum luu thanh chuoi: doc psql thay "Running" thay vi so 3, va chen
            // gia tri moi vao giua enum khong lam lech du lieu cu.
            builder.Property(x => x.Modality).HasColumnName("modality").HasMaxLength(20).IsRequired();
            builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(30).IsRequired();
            builder.Property(x => x.Visibility).HasColumnName("visibility").HasConversion<string>().HasMaxLength(20).IsRequired();

            // JSONB: moi loai bai toan mot hinh dang schema rieng ma khong them bang.
            ValueConverter<LabelSchema?, string> doiSchema = new ValueConverter<LabelSchema?, string>(
                v => JsonColumns.VietLabelSchema(v),
                s => JsonColumns.DocLabelSchema(s));

            builder.Property(x => x.LabelSchema)
                .HasColumnName("label_schema")
                .HasColumnType("jsonb")
                .HasConversion(doiSchema);

            // Tien theo CA DU AN (docs 3.18): thuong moi nguoi dat x so suat; ky quy tinh tu dong.
            builder.Property(x => x.RewardVnd).HasColumnName("reward_vnd").IsRequired();
            builder.Property(x => x.Slots).HasColumnName("slots").IsRequired();
            builder.Property(x => x.PassThresholdPercent).HasColumnName("pass_threshold_percent").IsRequired();
            builder.Property(x => x.FillSlotsMinPercent).HasColumnName("fill_slots_min_percent");

            // Thong so cham DA CHOT luc dang du an (kien truc 3.70): nguong dat t, lap suat trong (hai cot tren), lech cong cu
            // so (% khoang min-max) va nguong khop theo loai cong cu (jsonb {"bbox":0.5,...}). Khong doi sau khi dang.
            builder.Property(x => x.NumberTolerancePercent).HasColumnName("number_tolerance_percent").IsRequired().HasDefaultValue(0.0);
            // F1 gop toi thieu (quality.consensus_min_f1) chot cung luc (kien truc 3.74). 0.8 = mac dinh cua setting.
            builder.Property(x => x.ConsensusMinF1).HasColumnName("consensus_min_f1").IsRequired().HasDefaultValue(0.8);
            builder.Ignore(x => x.MatchThresholds);
            ValueConverter<Dictionary<string, double>, string> doiNguongKhop = new ValueConverter<Dictionary<string, double>, string>(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<Dictionary<string, double>>(s, (JsonSerializerOptions?)null) ?? new Dictionary<string, double>());
            ValueComparer<Dictionary<string, double>> soNguongKhop = new ValueComparer<Dictionary<string, double>>(
                (a, b) => a != null && b != null && a.Count == b.Count && a.All(cap => b.ContainsKey(cap.Key) && b[cap.Key] == cap.Value),
                v => v.Count,
                v => new Dictionary<string, double>(v));
            builder.Property<Dictionary<string, double>>("_matchThresholds")
                .HasColumnName("match_thresholds")
                .HasColumnType("jsonb")
                .IsRequired()
                .HasDefaultValueSql("'{}'::jsonb")
                .HasConversion(doiNguongKhop, soNguongKhop);
            builder.Property(x => x.QuestionCount).HasColumnName("question_count").IsRequired();
            builder.Property(x => x.Deadline).HasColumnName("deadline");
            builder.Property(x => x.GateUnitPriceVnd).HasColumnName("gate_unit_price_vnd").IsRequired();
            builder.Property(x => x.GateBudgetVnd).HasColumnName("gate_budget_vnd").IsRequired();

            builder.Property(x => x.AllowProfessional).HasColumnName("allow_professional").IsRequired();
            builder.Property(x => x.AllowLinkGateway).HasColumnName("allow_link_gateway").IsRequired();
            builder.Property(x => x.AllowCollaborative).HasColumnName("allow_collaborative").IsRequired();

            builder.Property(x => x.MinLevel).HasColumnName("min_level");
            builder.Property(x => x.MinReputation).HasColumnName("min_reputation");
            builder.Property(x => x.RequireEntranceTest).HasColumnName("require_entrance_test").IsRequired();
            builder.Property(x => x.EntranceQuestionCount).HasColumnName("entrance_question_count").IsRequired();
            builder.Property(x => x.EntrancePassPercent).HasColumnName("entrance_pass_percent").IsRequired();

            // Bao ve (muc 2.9, FP-01, FP-05).
            builder.Property(x => x.SensitiveContent).HasColumnName("sensitive_content").IsRequired().HasDefaultValue(false);
            builder.Property(x => x.ContentWarning).HasColumnName("content_warning").HasMaxLength(CotDb.CanhBaoNoiDung);
            builder.Property(x => x.NdaRequired).HasColumnName("nda_required").IsRequired().HasDefaultValue(false);
            builder.Property(x => x.NdaText).HasColumnName("nda_text").HasMaxLength(CotDb.VanBanNda);
            builder.Property(x => x.NdaVersion).HasColumnName("nda_version").IsRequired().HasDefaultValue(0);
            builder.Property(x => x.RequireVerifiedIdentity).HasColumnName("require_verified_identity").IsRequired().HasDefaultValue(false);

            // Nhan goi y (FL-02): mang text[].
            builder.Ignore(x => x.Domains);
            builder.Ignore(x => x.Languages);
            builder.Property<List<string>>("_domains").HasColumnName("domains").IsRequired().HasDefaultValueSql("'{}'::text[]");
            builder.Property<List<string>>("_languages").HasColumnName("languages").IsRequired().HasDefaultValueSql("'{}'::text[]");

            // Mau xem truoc tren cho du an (P1, 3.39): domain dat true khi tao. KHONG dung default DB cho bool — false la
            // gia tri "chua dat" cua EF nen se bi bo qua khi insert.
            builder.Property(x => x.PreviewEnabled).HasColumnName("preview_enabled").IsRequired();

            builder.Property(x => x.StatusReason).HasColumnName("status_reason").HasMaxLength(1000);
            builder.Property(x => x.WasEscrowed).HasColumnName("was_escrowed").IsRequired();

            // Lan gui duyet (1, 2, 3...) va nguyen nhan ve Nhap gan nhat (admin_rejected / owner_withdrew / approval_expired /
            // escrow_rejected) — kien truc 3.71.
            builder.Property(x => x.SubmissionRound).HasColumnName("submission_round").IsRequired().HasDefaultValue(0);
            builder.Property(x => x.ReturnedBy).HasColumnName("returned_by").HasMaxLength(30);
            builder.Property(x => x.PlatformFeePercent).HasColumnName("platform_fee_percent").IsRequired();
            builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
            builder.Property(x => x.SubmittedForApprovalAt).HasColumnName("submitted_for_approval_at");
            builder.Property(x => x.PublishedAt).HasColumnName("published_at");
            builder.Property(x => x.ClosedAt).HasColumnName("closed_at");
            builder.Property(x => x.FinishRequestedAt).HasColumnName("finish_requested_at");
            builder.Property(x => x.GradingStartedAt).HasColumnName("grading_started_at");
            builder.Property(x => x.DeleteFilesAfterClose).HasColumnName("delete_files_after_close").IsRequired().HasDefaultValue(false);
            builder.Property(x => x.FilesPurgedAt).HasColumnName("files_purged_at");
            builder.Property(x => x.HiddenByOwnerAt).HasColumnName("hidden_by_owner_at");

            // OPTIMISTIC CONCURRENCY (VD-D-11) bang cot he thong xmin cua Postgres.
            //
            // Moi lan mot dong bi UPDATE, Postgres tu doi xmin. EF doc xmin luc nap,
            // roi sinh:  UPDATE projects SET ... WHERE id = @id AND xmin = @xmin_cu
            // Hai request cung publish: ca hai nap thay Draft, nhung chi MOT cai
            // UPDATE khop xmin. Cai kia nhan 0 dong → EF nem
            // DbUpdateConcurrencyException → Api tra 409. Dieu kien nam TRONG cau
            // UPDATE, dung yeu cau cua D-11, ma luat chuyen trang thai van nam
            // trong aggregate.
            //
            // Shadow property: domain khong biet gi ve xmin.
            builder.Property<uint>("RowVersion").IsRowVersion();

            builder.HasIndex(x => x.OwnerId).HasDatabaseName("ix_projects_owner");

            // Trang duyet du an cua labeler: loc Running + Public.
            builder.HasIndex(x => new { x.Status, x.Visibility }).HasDatabaseName("ix_projects_status_visibility");

            // Tong quan admin (kien truc 3.56, gRPC StatsSource): dem du an publish / hoan thanh theo ngay.
            builder.HasIndex(x => x.PublishedAt).HasFilter("published_at IS NOT NULL").HasDatabaseName("ix_projects_publish");
            builder.HasIndex(x => x.ClosedAt).HasFilter("status = 'Completed'").HasDatabaseName("ix_projects_hoan_thanh");
        }
    }
}
