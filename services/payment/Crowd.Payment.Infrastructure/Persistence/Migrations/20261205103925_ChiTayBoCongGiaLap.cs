using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Payment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChiTayBoCongGiaLap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Bo cong gia lap (sandbox): so cua cong gia lap khong con ai ghi / doc. Chi tien rut chuyen sang chi tay qua
            // admin: lenh dang "Sending" (cho worker cu tra cuu cong gia lap) tro ve hang cho admin chuyen khoan.
            migrationBuilder.Sql("UPDATE payouts SET status = 'Requested' WHERE status = 'Sending';");

            migrationBuilder.DropTable(
                name: "sandbox_gateway_txns");

            migrationBuilder.DropIndex(
                name: "ix_payouts_dang_xu_ly",
                table: "payouts");

            migrationBuilder.DropColumn(
                name: "attempts",
                table: "payouts");

            migrationBuilder.DropColumn(
                name: "sent_at",
                table: "payouts");

            migrationBuilder.DropColumn(
                name: "gateway_count",
                table: "gateway_reconciliations");

            migrationBuilder.DropColumn(
                name: "gateway_status",
                table: "gateway_reconciliations");

            migrationBuilder.DropColumn(
                name: "gateway_total_vnd",
                table: "gateway_reconciliations");

            migrationBuilder.RenameColumn(
                name: "last_error",
                table: "payouts",
                newName: "failure_reason");

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by",
                table: "payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "payouts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_payouts_cho_chi",
                table: "payouts",
                column: "created_at",
                filter: "status = 'Requested'");

            migrationBuilder.CreateIndex(
                name: "ix_payouts_khong_chuyen",
                table: "payouts",
                column: "completed_at",
                filter: "status = 'Failed'");

            migrationBuilder.CreateIndex(
                name: "ux_payouts_provider_txn",
                table: "payouts",
                column: "provider_txn_id",
                unique: true,
                filter: "provider_txn_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payouts_cho_chi",
                table: "payouts");

            migrationBuilder.DropIndex(
                name: "ix_payouts_khong_chuyen",
                table: "payouts");

            migrationBuilder.DropIndex(
                name: "ux_payouts_provider_txn",
                table: "payouts");

            migrationBuilder.DropColumn(
                name: "reviewed_by",
                table: "payouts");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "payouts");

            migrationBuilder.RenameColumn(
                name: "failure_reason",
                table: "payouts",
                newName: "last_error");

            migrationBuilder.AddColumn<int>(
                name: "attempts",
                table: "payouts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sent_at",
                table: "payouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "gateway_count",
                table: "gateway_reconciliations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "gateway_status",
                table: "gateway_reconciliations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "gateway_total_vnd",
                table: "gateway_reconciliations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "sandbox_gateway_txns",
                columns: table => new
                {
                    provider_txn_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    amount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reference = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sandbox_gateway_txns", x => x.provider_txn_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payouts_dang_xu_ly",
                table: "payouts",
                column: "status",
                filter: "status IN ('Requested','Sending')");

            migrationBuilder.CreateIndex(
                name: "ix_sandbox_gateway_txns_luc",
                table: "sandbox_gateway_txns",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_sandbox_gateway_txns_ref",
                table: "sandbox_gateway_txns",
                column: "reference");
        }
    }
}
