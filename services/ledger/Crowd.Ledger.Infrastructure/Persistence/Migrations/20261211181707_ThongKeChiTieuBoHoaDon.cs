using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ThongKeChiTieuBoHoaDon : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // C30: bo hoa don (bang + trigger chan sua cua no di theo bang) va them bang tong hop chi tieu cua nguoi thue.
            // Khong chuyen du lieu: DB chi co du lieu seed, drop + seed lai (seed cong bang tong hop qua LedgerWriter).
            migrationBuilder.DropTable(
                name: "invoices");

            migrationBuilder.CreateTable(
                name: "business_spending_daily",
                columns: table => new
                {
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deposited_vnd = table.Column<long>(type: "bigint", nullable: false),
                    reserved_vnd = table.Column<long>(type: "bigint", nullable: false),
                    reward_paid_vnd = table.Column<long>(type: "bigint", nullable: false),
                    gate_paid_vnd = table.Column<long>(type: "bigint", nullable: false),
                    platform_fee_vnd = table.Column<long>(type: "bigint", nullable: false),
                    refunded_vnd = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_spending_daily", x => new { x.business_id, x.day, x.project_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_business_spending_daily_du_an",
                table: "business_spending_daily",
                columns: new[] { "business_id", "project_id", "day" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "business_spending_daily");

            migrationBuilder.CreateTable(
                name: "invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_in_words = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    buyer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    pass_through_vnd = table.Column<long>(type: "bigint", nullable: false),
                    period = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    seller_address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    seller_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    serial = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total_vnd = table.Column<long>(type: "bigint", nullable: false),
                    items = table.Column<string>(type: "jsonb", nullable: false),
                    pass_through = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoices", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_period",
                table: "invoices",
                column: "period");

            migrationBuilder.CreateIndex(
                name: "ux_invoices_business_period",
                table: "invoices",
                columns: new[] { "business_id", "period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_invoices_so",
                table: "invoices",
                columns: new[] { "serial", "number" },
                unique: true);
        }
    }
}
