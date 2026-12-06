using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Payment.Infrastructure.Persistence.Migrations
{
    /// <summary>Lenh chi: khong con khau tru thue nen so chuyen = so xin rut — net_vnd doi ten amount_vnd (kien truc 3.50).</summary>
    public partial class LenhChiBoSoThucNhan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "net_vnd",
                table: "payouts",
                newName: "amount_vnd");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "amount_vnd",
                table: "payouts",
                newName: "net_vnd");
        }
    }
}
