using System;
using Crowd.Assistant.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Assistant.Api.Persistence
{
    /// <summary>
    /// assistant_db (cong 5413). Bang messages la bang CHIA PHAN VUNG: EF khong tu tao duoc, migration tao bang cha + chi muc
    /// bang SQL (KhoiTao), con phan vung theo ngay do QuanLyPhanVung tao luc khoi dong va moi chu ky don. Entity van map binh thuong.
    /// </summary>
    public sealed class AssistantDbContext : DbContext
    {
        public AssistantDbContext(DbContextOptions<AssistantDbContext> options)
            : base(options)
        {
        }

        public DbSet<CuocTroChuyen> CuocTroChuyens => Set<CuocTroChuyen>();

        public DbSet<TinNhan> TinNhans => Set<TinNhan>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder == null)
            {
                throw new ArgumentNullException(nameof(modelBuilder));
            }

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<CuocTroChuyen>(b =>
            {
                b.ToTable("conversations");
                b.HasKey(x => x.Id);
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
                b.Property(x => x.Role).HasColumnName("role").HasMaxLength(CuocTroChuyen.CotVaiTro).IsRequired();
                b.Property(x => x.Title).HasColumnName("title").HasMaxLength(CuocTroChuyen.CotTieuDe);
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.Property(x => x.LastMessageAt).HasColumnName("last_message_at").IsRequired();
                b.Property(x => x.LastSeq).HasColumnName("last_seq").HasDefaultValue(0).IsRequired();
                b.Property(x => x.BusyUntil).HasColumnName("busy_until");
                b.Property(x => x.LastClientMessageId).HasColumnName("last_client_message_id");
                b.Property(x => x.LastQuestionSeq).HasColumnName("last_question_seq");
                b.Property(x => x.LastReplySeq).HasColumnName("last_reply_seq");

                // Danh sach cua toi, phan trang keyset theo (last_message_at, id) giam dan.
                b.HasIndex(x => new { x.UserId, x.LastMessageAt, x.Id })
                    .IsDescending(false, true, true)
                    .HasDatabaseName("ix_conversations_user_last_message");

                // Worker don cuoc tro chuyen het han.
                b.HasIndex(x => x.LastMessageAt).HasDatabaseName("ix_conversations_last_message_at");
            });

            // Bang cha messages do migration tao bang SQL (PARTITION BY RANGE); phan mo ta duoi day phai khop voi SQL do.
            modelBuilder.Entity<TinNhan>(b =>
            {
                b.ToTable("messages");
                b.HasKey(x => new { x.Id, x.CreatedAt });
                b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                b.Property(x => x.ConversationId).HasColumnName("conversation_id").IsRequired();
                b.Property(x => x.Seq).HasColumnName("seq").IsRequired();
                b.Property(x => x.Sender).HasColumnName("sender").HasMaxLength(10).IsRequired();
                b.Property(x => x.Text).HasColumnName("text").IsRequired();
                b.Property(x => x.Page).HasColumnName("page").HasMaxLength(300);
                b.Property(x => x.ActionsJson).HasColumnName("actions").HasColumnType("jsonb");
                b.Property(x => x.ToolsUsed).HasColumnName("tools_used").HasColumnType("text[]");
                b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
                b.HasIndex(x => new { x.ConversationId, x.Seq }).HasDatabaseName("ix_messages_conversation_seq");
            });
        }
    }
}
