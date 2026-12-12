using System;
using System.Collections.Generic;
using Crowd.Identity.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crowd.Identity.Api.Persistence.Configurations
{
    public sealed class UserConfiguration : IEntityTypeConfiguration<User>
    {
        public void Configure(EntityTypeBuilder<User> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            builder.ToTable("users");

            builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            builder.HasKey(x => x.Id);

            builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();

            // UNIQUE o tang database, khong chi o tang code. Hai nguoi dang ky
            // cung mot email cung luc se ca hai lot qua phep kiem "email da ton
            // tai chua" — TOCTOU. Rang buoc nay la thu chan duoc.
            builder.HasIndex(x => x.Email).IsUnique().HasDatabaseName("ux_users_email");

            // Username: cung ly do — UNIQUE o database chan hai nguoi chon cung ten mot luc.
            builder.Property(x => x.Username).HasColumnName("username").HasMaxLength(30).IsRequired();
            builder.HasIndex(x => x.Username).IsUnique().HasDatabaseName("ux_users_username");

            builder.Property(x => x.PasswordHash)
                .HasColumnName("password_hash").HasMaxLength(200).IsRequired();
            builder.Property(x => x.DisplayName)
                .HasColumnName("display_name").HasMaxLength(100).IsRequired();

            // Luu enum thanh chuoi: doc bang tay trong psql thay "active" thay
            // vi so 0, va chen them trang thai moi khong lam lech du lieu cu.
            builder.Property(x => x.Status)
                .HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();

            builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            builder.Property(x => x.BlockedAt).HasColumnName("blocked_at");

            // Tong quan admin (kien truc 3.56, gRPC StatsSource): dem nguoi dang ky / bi khoa theo ngay — quet khoang index.
            builder.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_users_tao");
            builder.HasIndex(x => x.BlockedAt).HasFilter("blocked_at IS NOT NULL").HasDatabaseName("ix_users_bi_khoa");

            builder.Property(x => x.BlockedReason).HasColumnName("blocked_reason").HasMaxLength(1000);
            builder.Property(x => x.EmailVerifiedAt).HasColumnName("email_verified_at");
            builder.Property(x => x.Bio).HasColumnName("bio").HasMaxLength(500);
            builder.Property(x => x.AvatarKey).HasColumnName("avatar_key").HasMaxLength(300);

            // Ma nguoi xem (C24): 8 ky tu, tra nguoc admin = MOT lan doc theo chi muc UNIQUE (khong quet bang). Cho phep
            // nhieu dong NULL (tai khoan truoc C24, lap day luc mo ho so lan dau); UNIQUE chan hai tai khoan trung ma.
            builder.Property(x => x.ViewerCode).HasColumnName("viewer_code").HasMaxLength(8);
            builder.HasIndex(x => x.ViewerCode).IsUnique().HasDatabaseName("ux_users_viewer_code");

            // Ky nang (FL-01): ba mang text[] giong roles.
            builder.Ignore(x => x.Domains);
            builder.Ignore(x => x.Languages);
            builder.Ignore(x => x.Modalities);
            builder.Ignore(x => x.DaXacThucEmail);
            builder.Property<List<string>>("_domains").HasColumnName("skill_domains").IsRequired();
            builder.Property<List<string>>("_languages").HasColumnName("skill_languages").IsRequired();
            builder.Property<List<string>>("_modalities").HasColumnName("skill_modalities").IsRequired();

            // Roles la thuoc tinh CHI DOC; thu that su luu xuong database la
            // truong private _roles. Postgres luu thanh mang text[].
            builder.Ignore(x => x.Roles);
            builder.Property<List<string>>("_roles").HasColumnName("roles").IsRequired();
        }
    }
}
