using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ThongSoChamChotLucDang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "match_thresholds",
                table: "projects",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<double>(
                name: "number_tolerance_percent",
                table: "projects",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "returned_by",
                table: "projects",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "submission_round",
                table: "projects",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "match_thresholds",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "number_tolerance_percent",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "returned_by",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "submission_round",
                table: "projects");
        }
    }
}
