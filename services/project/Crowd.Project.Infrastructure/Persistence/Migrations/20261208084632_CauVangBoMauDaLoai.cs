using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.54: cau vang KIEM TRA cung la mot mau (samples) — labeler co the bao loi no (dap an vang sai thi hay
    /// bi bao) va mau bi loai (excluded_at). Truoc day v_gate_gold KHONG loc mau da loai: gate van giu dap an cua cau
    /// vang da loai trong khi noi dung cua no (v_gate_samples da loc) khong con → khach nhan bo cau thieu cau vang roi
    /// nop bi 400, hoac phien da phat truoc luc loai bi cham TRUOT oan.
    ///
    /// Luat "cau vang nao con dung duoc" nam o chu du lieu, giong v_gate_samples: mau da nap xong, chua bi loai.
    /// Giu nguyen ten / thu tu / kieu cot nen CREATE OR REPLACE duoc, grant con nguyen.
    /// samples phan vung HASH(project_id): JOIN theo ca project_id de Postgres chi doc dung phan vung.
    /// </summary>
    public partial class CauVangBoMauDaLoai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR REPLACE VIEW v_gate_gold AS
SELECT gi.sample_id,
       gi.project_id,
       gi.expected_task_type AS task_type,
       gi.expected_schema_version AS schema_version,
       gi.expected_payload
FROM gold_items gi
JOIN v_gate_projects g ON g.project_id = gi.project_id
JOIN samples s ON s.project_id = gi.project_id AND s.id = gi.sample_id
WHERE gi.purpose = 'QualityCheck'
  AND s.ingest_state = 'ready'
  AND s.excluded_at IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR REPLACE VIEW v_gate_gold AS
SELECT gi.sample_id,
       gi.project_id,
       gi.expected_task_type AS task_type,
       gi.expected_schema_version AS schema_version,
       gi.expected_payload
FROM gold_items gi
JOIN v_gate_projects g ON g.project_id = gi.project_id
WHERE gi.purpose = 'QualityCheck';");
        }
    }
}
