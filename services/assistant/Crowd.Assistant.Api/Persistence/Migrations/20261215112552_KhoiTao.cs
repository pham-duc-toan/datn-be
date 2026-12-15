using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Assistant.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KhoiTao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_message_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seq = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    busy_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_client_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_question_seq = table.Column<int>(type: "integer", nullable: true),
                    last_reply_seq = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversations", x => x.id);
                });

            // messages: bang CHIA PHAN VUNG theo created_at (moi ngay UTC mot phan vung messages_pYYYYMMDD). EF khong tu tao duoc nen
            // tao bang cha + chi muc bang SQL. Khoa chinh phai chua cot phan vung. Khong khoa ngoai (bo phan vung khong phai kiem
            // khoa ngoai), khong phan vung DEFAULT (tin roi vao do khong bao gio duoc don). Phan vung theo ngay do QuanLyPhanVung
            // tao (luc khoi dong + moi chu ky don), khong nam trong migration. Chi muc tren bang cha → moi phan vung co chi muc rieng.
            migrationBuilder.Sql(@"
                CREATE TABLE messages (
                    id uuid NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    conversation_id uuid NOT NULL,
                    seq integer NOT NULL,
                    sender character varying(10) NOT NULL,
                    text text NOT NULL,
                    page character varying(300) NULL,
                    actions jsonb NULL,
                    tools_used text[] NULL,
                    CONSTRAINT ""PK_messages"" PRIMARY KEY (id, created_at),
                    CONSTRAINT ""CK_messages_sender"" CHECK (sender IN ('user', 'assistant'))
                ) PARTITION BY RANGE (created_at);

                CREATE INDEX ix_messages_conversation_seq ON messages (conversation_id, seq);");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_last_message_at",
                table: "conversations",
                column: "last_message_at");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_user_last_message",
                table: "conversations",
                columns: new[] { "user_id", "last_message_at", "id" },
                descending: new[] { false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversations");

            migrationBuilder.DropTable(
                name: "messages");
        }
    }
}
