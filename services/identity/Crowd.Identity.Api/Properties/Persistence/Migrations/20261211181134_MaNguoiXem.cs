using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Identity.Api.Properties.Persistence.Migrations
{
    /// <summary>
    /// C24: cot users.viewer_code (ma nguoi xem 8 ky tu, tat dinh tu id) + chi muc UNIQUE de admin tra nguoc ma → tai khoan
    /// ma khong quet bang. Cot nullable: tai khoan cu duoc lap day luc mo ho so lan dau; Postgres cho nhieu dong NULL trong chi muc unique.
    /// </summary>
    public partial class MaNguoiXem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_users_viewer_code",
                table: "users");

            migrationBuilder.DropColumn(
                name: "viewer_code",
                table: "users");
        }
    }
}
