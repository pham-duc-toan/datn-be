using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Identity.Api.Properties.Persistence.Migrations
{
    /// <summary>
    /// Bo cot users.viewer_code va chi muc ux_users_viewer_code: frontend khong con ve chu mo "ma nguoi xem" len mau,
    /// khung bao ve chi con che noi dung (kien truc 3.73).
    /// </summary>
    public partial class BoMaNguoiXem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_users_viewer_code",
                table: "users");

            migrationBuilder.DropColumn(
                name: "viewer_code",
                table: "users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "viewer_code",
                table: "users",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_users_viewer_code",
                table: "users",
                column: "viewer_code",
                unique: true);
        }
    }
}
