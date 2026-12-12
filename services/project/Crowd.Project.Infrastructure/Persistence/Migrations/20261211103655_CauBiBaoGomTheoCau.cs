using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CauBiBaoGomTheoCau : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sample_reports_du_an",
                table: "sample_reports");

            migrationBuilder.DropIndex(
                name: "ix_sample_reports_mau",
                table: "sample_reports");

            migrationBuilder.CreateTable(
                name: "ingest_duplicate_counters",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    skipped_count = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ingest_duplicate_counters", x => x.project_id);
                    table.ForeignKey(
                        name: "FK_ingest_duplicate_counters_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_samples_da_loai",
                table: "samples",
                column: "project_id",
                filter: "excluded_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sample_reports_mau",
                table: "sample_reports",
                columns: new[] { "project_id", "sample_id" })
                .Annotation("Npgsql:IndexInclude", new[] { "state", "created_at", "reason" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ingest_duplicate_counters");

            migrationBuilder.DropIndex(
                name: "ix_samples_da_loai",
                table: "samples");

            migrationBuilder.DropIndex(
                name: "ix_sample_reports_mau",
                table: "sample_reports");

            migrationBuilder.CreateIndex(
                name: "ix_sample_reports_du_an",
                table: "sample_reports",
                columns: new[] { "project_id", "state", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sample_reports_mau",
                table: "sample_reports",
                columns: new[] { "project_id", "sample_id" });
        }
    }
}
