using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Identity.Api.Properties.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChiMucThongKeTongQuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_users_bi_khoa",
                table: "users",
                column: "blocked_at",
                filter: "blocked_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_users_tao",
                table: "users",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_identity_verifications_da_duyet",
                table: "identity_verifications",
                column: "reviewed_at",
                filter: "status = 'Verified'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_bi_khoa",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_users_tao",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_identity_verifications_da_duyet",
                table: "identity_verifications");
        }
    }
}
