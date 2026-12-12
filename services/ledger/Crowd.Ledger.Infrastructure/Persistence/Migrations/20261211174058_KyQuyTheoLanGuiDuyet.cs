using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Ky quy theo (du an, lan gui duyet) — C15 / C16, kien truc 3.71: du an bi tu choi / rut ve Nhap roi gui lai thi ky quy lan
    /// moi. Khoa chinh doi thanh (project_id, submission_round); chi muc duy nhat MOT PHAN bao dam moi du an chi co mot ky quy
    /// "dang hieu luc" (state khac Returned). View v_gate_budgets chi doc dong dang hieu luc de van mot dong / du an cho gate.
    /// Du lieu that chi la seed (drop + seed lai) nen khong co buoc chuyen du lieu cu.
    /// </summary>
    public partial class KyQuyTheoLanGuiDuyet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_project_escrows",
                table: "project_escrows");

            migrationBuilder.AddColumn<int>(
                name: "submission_round",
                table: "project_escrows",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddPrimaryKey(
                name: "PK_project_escrows",
                table: "project_escrows",
                columns: new[] { "project_id", "submission_round" });

            migrationBuilder.CreateIndex(
                name: "ux_project_escrows_dang_giu",
                table: "project_escrows",
                column: "project_id",
                unique: true,
                filter: "state <> 'Returned'");

            migrationBuilder.Sql(@"
DROP VIEW IF EXISTS v_gate_budgets;
CREATE VIEW v_gate_budgets AS
SELECT e.project_id,
       CASE WHEN e.state = 'Active' AND e.slots > 0
            THEN GREATEST(0, LEAST(
                     e.gate_budget_vnd,
                     e.reserved_vnd - e.slots::bigint * (e.reward_vnd + e.platform_fee_vnd)))
            ELSE 0
       END AS cap_vnd,
       e.gate_spent_vnd AS spent_vnd
FROM project_escrows e
WHERE e.allow_link_gateway AND e.state <> 'Returned';
GRANT SELECT ON v_gate_budgets TO gate_reader;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP VIEW IF EXISTS v_gate_budgets;
CREATE VIEW v_gate_budgets AS
SELECT e.project_id,
       CASE WHEN e.state = 'Active' AND e.slots > 0
            THEN GREATEST(0, LEAST(
                     e.gate_budget_vnd,
                     e.reserved_vnd - e.slots::bigint * (e.reward_vnd + e.platform_fee_vnd)))
            ELSE 0
       END AS cap_vnd,
       e.gate_spent_vnd AS spent_vnd
FROM project_escrows e
WHERE e.allow_link_gateway;
GRANT SELECT ON v_gate_budgets TO gate_reader;");

            migrationBuilder.DropPrimaryKey(
                name: "PK_project_escrows",
                table: "project_escrows");

            migrationBuilder.DropIndex(
                name: "ux_project_escrows_dang_giu",
                table: "project_escrows");

            migrationBuilder.DropColumn(
                name: "submission_round",
                table: "project_escrows");

            migrationBuilder.AddPrimaryKey(
                name: "PK_project_escrows",
                table: "project_escrows",
                column: "project_id");
        }
    }
}
