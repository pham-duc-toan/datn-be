using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Payment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DoiSoatVoiCong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gateway_reconciliations",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gateway_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ledger_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gateway_count = table.Column<int>(type: "integer", nullable: false),
                    gateway_total_vnd = table.Column<long>(type: "bigint", nullable: false),
                    system_count = table.Column<int>(type: "integer", nullable: false),
                    system_total_vnd = table.Column<long>(type: "bigint", nullable: false),
                    ledger_count = table.Column<int>(type: "integer", nullable: false),
                    ledger_total_vnd = table.Column<long>(type: "bigint", nullable: false),
                    mismatch_count = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    detail = table.Column<string>(type: "jsonb", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gateway_reconciliations", x => new { x.day, x.provider });
                });

            migrationBuilder.CreateTable(
                name: "sandbox_gateway_txns",
                columns: table => new
                {
                    provider_txn_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reference = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sandbox_gateway_txns", x => x.provider_txn_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payouts_thanh_cong",
                table: "payouts",
                column: "completed_at",
                filter: "status = 'Succeeded'");

            migrationBuilder.CreateIndex(
                name: "ix_intents_thanh_cong",
                table: "payment_intents",
                column: "completed_at",
                filter: "status = 'Succeeded'");

            migrationBuilder.CreateIndex(
                name: "ix_sandbox_gateway_txns_luc",
                table: "sandbox_gateway_txns",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_sandbox_gateway_txns_ref",
                table: "sandbox_gateway_txns",
                column: "reference");

            // Truoc 3.48 cong gia lap khong giu so. Dung lai so cua cong tu cac lenh no DA xu ly thanh cong (nap qua
            // trang thanh toan sandbox, chi tien ra — moi lenh chi deu qua cong sandbox), luc = luc hoan tat.
            migrationBuilder.Sql(@"
INSERT INTO sandbox_gateway_txns (provider_txn_id, kind, reference, amount_vnd, occurred_at)
SELECT provider_txn_id, 'nap', id, amount_vnd, completed_at
FROM payment_intents
WHERE provider = 'sandbox' AND status = 'Succeeded' AND provider_txn_id IS NOT NULL AND completed_at IS NOT NULL
ON CONFLICT (provider_txn_id) DO NOTHING;

INSERT INTO sandbox_gateway_txns (provider_txn_id, kind, reference, amount_vnd, occurred_at)
SELECT provider_txn_id, 'chi', id, net_vnd, completed_at
FROM payouts
WHERE status = 'Succeeded' AND provider_txn_id IS NOT NULL AND completed_at IS NOT NULL
ON CONFLICT (provider_txn_id) DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gateway_reconciliations");

            migrationBuilder.DropTable(
                name: "sandbox_gateway_txns");

            migrationBuilder.DropIndex(
                name: "ix_payouts_thanh_cong",
                table: "payouts");

            migrationBuilder.DropIndex(
                name: "ix_intents_thanh_cong",
                table: "payment_intents");
        }
    }
}
