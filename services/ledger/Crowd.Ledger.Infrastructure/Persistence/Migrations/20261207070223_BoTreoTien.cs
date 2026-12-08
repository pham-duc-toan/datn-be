using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.52: bo treo tien. Bang holds (khoan treo co trang thai Held/Released/Withheld) thay bang earnings (khoan
    /// thu, khong trang thai — tien vao thang labeler:{id}:available). DB chi chua seed: xoa va seed lai, khong chuyen du
    /// lieu cu (so du tai khoan labeler:*:pending va platform:withheld cua DB cu se khong con duong nao doc toi).
    /// </summary>
    public partial class BoTreoTien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "holds");

            migrationBuilder.CreateTable(
                name: "earnings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: true),
                    labeler_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    earned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_earnings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_earnings_du_an",
                table: "earnings",
                columns: new[] { "project_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_earnings_thu_nhap",
                table: "earnings",
                columns: new[] { "labeler_id", "earned_at" });

            migrationBuilder.CreateIndex(
                name: "ux_earnings_source",
                table: "earnings",
                columns: new[] { "source_id", "kind" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "earnings");

            migrationBuilder.CreateTable(
                name: "holds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    held_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    labeler_id = table.Column<Guid>(type: "uuid", nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_holds", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_holds_den_han",
                table: "holds",
                column: "release_at",
                filter: "state = 'Held'");

            migrationBuilder.CreateIndex(
                name: "ix_holds_link_dang_treo",
                table: "holds",
                column: "link_id",
                filter: "link_id IS NOT NULL AND state = 'Held'");

            migrationBuilder.CreateIndex(
                name: "ix_holds_thu_nhap",
                table: "holds",
                columns: new[] { "labeler_id", "held_at" });

            migrationBuilder.CreateIndex(
                name: "ux_holds_source",
                table: "holds",
                columns: new[] { "source_id", "kind" },
                unique: true);
        }
    }
}
