using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Bo thue (kien truc 3.50): lenh rut khong khau tru thue (so chuyen = so xin rut, bo tax_vnd / net_vnd); hoa don
    /// thang khong tach VAT, khong ma so thue, khong dia chi nguoi mua. Thue de o huong phat trien.
    /// </summary>
    public partial class BoThue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "net_vnd",
                table: "withdrawals");

            migrationBuilder.DropColumn(
                name: "tax_vnd",
                table: "withdrawals");

            migrationBuilder.DropColumn(
                name: "buyer_address",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "buyer_tax_code",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "seller_tax_code",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "total_net_vnd",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "total_vat_vnd",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "vat_percent",
                table: "invoices");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "net_vnd",
                table: "withdrawals",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "tax_vnd",
                table: "withdrawals",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "buyer_address",
                table: "invoices",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "buyer_tax_code",
                table: "invoices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "seller_tax_code",
                table: "invoices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "total_net_vnd",
                table: "invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "total_vat_vnd",
                table: "invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "vat_percent",
                table: "invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
