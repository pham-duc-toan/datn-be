using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Bo cong tac "Xem truoc tren cho du an": moi du an LUON hien MOT mau xem truoc that tren the cho (tru NDA / nhay cam / rieng tu).
    /// View v_reco_preview_samples phai tao lai KHONG con loc p.preview_enabled (view phu thuoc cot nen phai bo view truoc khi bo cot).
    /// </summary>
    public partial class BoCongTacXemTruoc : Migration
    {
        private const string ViewBoLoc = @"
CREATE VIEW v_reco_preview_samples AS
SELECT DISTINCT ON (s.project_id)
       s.project_id,
       s.id AS sample_id,
       s.modality,
       s.storage_key,
       s.content,
       s.metadata,
       s.question
FROM projects p
JOIN samples s ON s.project_id = p.id
WHERE p.status = 'Running'
  AND NOT p.nda_required
  AND NOT p.sensitive_content
  AND p.visibility <> 'Private'
  AND s.ingest_state = 'ready'
  AND s.excluded_at IS NULL
  AND NOT EXISTS (SELECT 1 FROM gold_items g WHERE g.project_id = s.project_id AND g.sample_id = s.id)
ORDER BY s.project_id, s.created_at, s.id;";

        private const string ViewCoLoc = @"
CREATE VIEW v_reco_preview_samples AS
SELECT DISTINCT ON (s.project_id)
       s.project_id,
       s.id AS sample_id,
       s.modality,
       s.storage_key,
       s.content,
       s.metadata,
       s.question
FROM projects p
JOIN samples s ON s.project_id = p.id
WHERE p.status = 'Running'
  AND p.preview_enabled
  AND NOT p.nda_required
  AND NOT p.sensitive_content
  AND p.visibility <> 'Private'
  AND s.ingest_state = 'ready'
  AND s.excluded_at IS NULL
  AND NOT EXISTS (SELECT 1 FROM gold_items g WHERE g.project_id = s.project_id AND g.sample_id = s.id)
ORDER BY s.project_id, s.created_at, s.id;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_reco_preview_samples;");
            migrationBuilder.Sql(ViewBoLoc);
            migrationBuilder.Sql("GRANT SELECT ON v_reco_preview_samples TO reco_reader;");

            migrationBuilder.DropColumn(
                name: "preview_enabled",
                table: "projects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "preview_enabled",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("DROP VIEW IF EXISTS v_reco_preview_samples;");
            migrationBuilder.Sql(ViewCoLoc);
            migrationBuilder.Sql("GRANT SELECT ON v_reco_preview_samples TO reco_reader;");
        }
    }
}
