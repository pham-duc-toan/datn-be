using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChiMucThongKeTongQuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_projects_hoan_thanh",
                table: "projects",
                column: "closed_at",
                filter: "status = 'Completed'");

            migrationBuilder.CreateIndex(
                name: "ix_projects_publish",
                table: "projects",
                column: "published_at",
                filter: "published_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_project_collections_da_cham",
                table: "project_collections",
                column: "graded_at",
                filter: "graded_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_khieu_nai",
                table: "attempts",
                column: "appealed_at",
                filter: "appealed_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_nop",
                table: "attempts",
                column: "submitted_at",
                filter: "submitted_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_projects_hoan_thanh",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_publish",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_project_collections_da_cham",
                table: "project_collections");

            migrationBuilder.DropIndex(
                name: "ix_attempts_khieu_nai",
                table: "attempts");

            migrationBuilder.DropIndex(
                name: "ix_attempts_nop",
                table: "attempts");
        }
    }
}
