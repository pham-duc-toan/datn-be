using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Payment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChiMucLenhChiTheoNguoiRut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_payouts_nguoi_rut",
                table: "payouts",
                columns: new[] { "labeler_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payouts_nguoi_rut",
                table: "payouts");
        }
    }
}
