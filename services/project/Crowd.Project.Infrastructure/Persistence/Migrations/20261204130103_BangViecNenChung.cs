using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BangViecNenChung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dedupe_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    result = table.Column<string>(type: "jsonb", nullable: true),
                    progress = table.Column<int>(type: "integer", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jobs", x => x.id);
                    table.CheckConstraint("ck_jobs_state", "state IN ('queued','processing','done','failed')");
                    table.ForeignKey(
                        name: "FK_jobs_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_jobs_cho",
                table: "jobs",
                column: "created_at",
                filter: "state IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "ix_jobs_project",
                table: "jobs",
                columns: new[] { "project_id", "kind", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_jobs_dang_chay",
                table: "jobs",
                columns: new[] { "kind", "project_id", "dedupe_key" },
                unique: true,
                filter: "state IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "ux_jobs_zip_khoa",
                table: "jobs",
                column: "dedupe_key",
                unique: true,
                filter: "kind = 'zip_import'");
            // Chuyen viec cu sang bang chung (kien truc 3.46). Lan xuat: ready → done, file/van tay vao result.
            migrationBuilder.Sql(@"
INSERT INTO jobs (id, kind, project_id, dedupe_key, state, payload, result, progress, requested_by, attempts,
                  next_attempt_at, error, created_at, started_at, finished_at, expires_at)
SELECT id, 'export', project_id, format,
       CASE state WHEN 'ready' THEN 'done' ELSE state END,
       jsonb_build_object('format', format),
       CASE WHEN state = 'ready' THEN jsonb_build_object(
           'storageKey', storage_key, 'fileName', file_name, 'contentType', content_type,
           'sizeBytes', size_bytes, 'fingerprint', result_fingerprint, 'sampleCount', sample_count) END,
       0, requested_by, CASE WHEN started_at IS NULL THEN 0 ELSE 1 END,
       NULL, error, created_at, started_at, finished_at, NULL
FROM export_jobs;");

            // Phieu ZIP: khoa file la khoa chong trung, so file da doc la tien do.
            migrationBuilder.Sql(@"
INSERT INTO jobs (id, kind, project_id, dedupe_key, state, payload, result, progress, requested_by, attempts,
                  next_attempt_at, error, created_at, started_at, finished_at, expires_at)
SELECT id, 'zip_import', project_id, storage_key, state,
       jsonb_build_object('storageKey', storage_key, 'originalName', original_name, 'sizeBytes', size_bytes),
       CASE WHEN state = 'done' THEN jsonb_build_object('imageCount', image_count, 'skippedCount', skipped_count) END,
       processed_count, NULL, CASE WHEN started_at IS NULL THEN 0 ELSE 1 END,
       NULL, left(error, 1000), created_at, started_at, finished_at, NULL
FROM zip_imports;");

            migrationBuilder.DropTable(
                name: "export_jobs");

            migrationBuilder.DropTable(
                name: "zip_imports");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jobs");

            migrationBuilder.CreateTable(
                name: "export_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    format = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    result_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sample_count = table.Column<int>(type: "integer", nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_export_jobs", x => x.id);
                    table.CheckConstraint("ck_export_jobs_file_khi_xong", "(state = 'ready') = (storage_key IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_export_jobs_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "zip_imports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    error = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    image_count = table.Column<int>(type: "integer", nullable: false),
                    original_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    processed_count = table.Column<int>(type: "integer", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    skipped_count = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_zip_imports", x => x.id);
                    table.ForeignKey(
                        name: "FK_zip_imports_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_export_jobs_project_format",
                table: "export_jobs",
                columns: new[] { "project_id", "format", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_export_jobs_dang_cho",
                table: "export_jobs",
                columns: new[] { "project_id", "format" },
                unique: true,
                filter: "state IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "ix_zip_imports_dang_cho",
                table: "zip_imports",
                column: "state",
                filter: "state IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "ix_zip_imports_project",
                table: "zip_imports",
                columns: new[] { "project_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_zip_imports_storage_key",
                table: "zip_imports",
                column: "storage_key",
                unique: true);
        }
    }
}
