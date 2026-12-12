using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Link.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BoBaoCaoLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "link_reports");

            migrationBuilder.DropIndex(
                name: "ix_links_cho_kiem_duyet",
                table: "links");

            migrationBuilder.DropColumn(
                name: "needs_review",
                table: "links");

            migrationBuilder.DropColumn(
                name: "report_count",
                table: "links");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "needs_review",
                table: "links",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "report_count",
                table: "links",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "link_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ip_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_link_reports", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_links_cho_kiem_duyet",
                table: "links",
                column: "updated_at",
                filter: "needs_review");

            migrationBuilder.CreateIndex(
                name: "ux_link_reports_link_ip",
                table: "link_reports",
                columns: new[] { "link_id", "ip_hash" },
                unique: true);
        }
    }
}
