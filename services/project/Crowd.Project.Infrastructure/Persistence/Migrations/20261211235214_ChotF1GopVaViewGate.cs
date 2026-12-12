using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.74: (1) F1 gop toi thieu (quality.consensus_min_f1) chot vao du an cung luc voi cac thong so cham khac
    /// (cot projects.consensus_min_f1; quality-svc doc qua gRPC QualityData.GetProject); (2) v_gate_projects them hai cot o
    /// CUOI — match_thresholds (jsonb) va number_tolerance_percent — de gate cham cau vang theo ban DA CHOT cua du an
    /// (CREATE OR REPLACE VIEW chi cho them cot o cuoi nen v_gate_samples / v_gate_gold khong bi anh huong); (3) bo hai cot
    /// samples.media_state / media_error khong con ai doc / ghi tu khi bo watermark va buoc chuan bi video (C23).
    /// </summary>
    public partial class ChotF1GopVaViewGate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "media_error",
                table: "samples");

            migrationBuilder.DropColumn(
                name: "media_state",
                table: "samples");

            migrationBuilder.AddColumn<double>(
                name: "consensus_min_f1",
                table: "projects",
                type: "double precision",
                nullable: false,
                defaultValue: 0.80000000000000004);

            migrationBuilder.Sql(@"
CREATE OR REPLACE VIEW v_gate_projects AS
SELECT p.id AS project_id,
       p.owner_id,
       p.modality,
       p.label_schema,
       p.gate_unit_price_vnd AS unit_price_vnd,
       (p.gate_unit_price_vnd * p.platform_fee_percent) / 100 AS platform_fee_vnd,
       CASE WHEN p.status = 'Paused' THEN 'Paused' ELSE 'Running' END AS status,
       p.match_thresholds,
       p.number_tolerance_percent
FROM projects p
WHERE p.allow_link_gateway
  AND p.published_at IS NOT NULL
  AND p.status IN ('Running', 'Paused', 'Grading');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Khong lui: bo hai cot moi khoi v_gate_projects can DROP VIEW (keo theo v_gate_samples / v_gate_gold). CSDL chi
            // chua du lieu seed — muon quay lai thi drop CSDL project va seed lai (quy uoc du an).
            throw new NotSupportedException("Khong lui duoc migration ChotF1GopVaViewGate: drop CSDL project va seed lai.");
        }
    }
}
