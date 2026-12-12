using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NhacLenhRutQuaHanVaCanhBaoBen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "payout_overdue_notified_at",
                table: "withdrawals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reconciliation_alerts",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_alert_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    alert_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reconciliation_alerts", x => x.key);
                });

            migrationBuilder.CreateIndex(
                name: "ix_withdrawals_cho_bao_qua_han",
                table: "withdrawals",
                column: "created_at",
                filter: "state = 'Requested' AND payout_overdue_notified_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reconciliation_alerts");

            migrationBuilder.DropIndex(
                name: "ix_withdrawals_cho_bao_qua_han",
                table: "withdrawals");

            migrationBuilder.DropColumn(
                name: "payout_overdue_notified_at",
                table: "withdrawals");
        }
    }
}
