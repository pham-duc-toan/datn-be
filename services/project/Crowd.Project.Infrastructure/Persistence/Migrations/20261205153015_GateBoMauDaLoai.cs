using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Cong link khong phat mau DA BI LOAI (samples.excluded_at, kien truc 3.50):
    ///   - v_gate_samples loc them excluded_at IS NULL — du an nap moi khong co mau da loai;
    ///   - v_gate_excluded: mau da loai cua du an dang len cong, gate doc TANG DAN theo excluded_at moi chu ky nap
    ///     (gate.cache_refresh_interval) de bo mau khoi bo nho cua du an da nap tu truoc;
    ///   - index mot phan tren excluded_at (chi dong da loai — rat it so voi tong so mau) de lan doc tang dan khong
    ///     quet bang samples. samples phan vung HASH(project_id): index tao tren bang cha, Postgres tu tao o moi phan vung.
    /// Giu nguyen ten / thu tu / kieu cot cua v_gate_samples nen CREATE OR REPLACE duoc, grant con nguyen.
    /// </summary>
    public partial class GateBoMauDaLoai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR REPLACE VIEW v_gate_samples AS
SELECT s.id AS sample_id,
       s.project_id,
       s.modality,
       s.storage_key,
       s.content,
       s.metadata,
       s.question::character varying AS question
FROM samples s
JOIN v_gate_projects g ON g.project_id = s.project_id
WHERE s.ingest_state = 'ready'
  AND s.excluded_at IS NULL;

CREATE INDEX IF NOT EXISTS ix_samples_excluded_at ON samples (excluded_at) WHERE excluded_at IS NOT NULL;

CREATE VIEW v_gate_excluded AS
SELECT s.id AS sample_id,
       s.project_id,
       s.excluded_at
FROM samples s
JOIN v_gate_projects g ON g.project_id = s.project_id
WHERE s.excluded_at IS NOT NULL;

GRANT SELECT ON v_gate_excluded TO gate_reader;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP VIEW IF EXISTS v_gate_excluded;
DROP INDEX IF EXISTS ix_samples_excluded_at;

CREATE OR REPLACE VIEW v_gate_samples AS
SELECT s.id AS sample_id,
       s.project_id,
       s.modality,
       s.storage_key,
       s.content,
       s.metadata,
       s.question::character varying AS question
FROM samples s
JOIN v_gate_projects g ON g.project_id = s.project_id
WHERE s.ingest_state = 'ready';");
        }
    }
}
