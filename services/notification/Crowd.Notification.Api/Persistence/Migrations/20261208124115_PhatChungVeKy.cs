using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Notification.Api.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.55: (1) thong bao toan he thong luu MOT dong phat chung (user_id = ma danh rieng) — them cot
    /// notifications.email_cursor (tien do dot email) va bang broadcast_cursors (con tro da doc cua tung nguoi);
    /// (2) ve WebSocket ky HMAC, khong luu — bo bang realtime_tickets.
    /// Dong he_thong cu (moi nguoi mot ban, tao truoc 3.55) giu nguyen, het han giu thi tu xoa.
    /// </summary>
    public partial class PhatChungVeKy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realtime_tickets");

            migrationBuilder.AddColumn<Guid>(
                name: "email_cursor",
                table: "notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "broadcast_cursors",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    read_upto = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_broadcast_cursors", x => x.user_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_broadcast_cursors_read_upto",
                table: "broadcast_cursors",
                column: "read_upto");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "broadcast_cursors");

            migrationBuilder.DropColumn(
                name: "email_cursor",
                table: "notifications");

            migrationBuilder.CreateTable(
                name: "realtime_tickets",
                columns: table => new
                {
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realtime_tickets", x => x.token_hash);
                });
        }
    }
}
