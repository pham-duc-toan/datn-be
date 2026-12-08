using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.54: v_gate_budgets tra TRAN ngan sach cong link (cap_vnd) thay cho "con lai" (remaining_vnd).
    ///
    /// Vi sao: "con lai" = tran − gate_spent_vnd, ma gate_spent_vnd chi tang khi ledger XU LY XONG click.validated —
    /// luon tre so voi luc gate phat luot. Gate tru phan "da tieu tai cho" trong RAM roi xoa ve 0 moi lan nap lai →
    /// quen cac luot dang tren duong, nhieu pod thi moi pod tu dem → phat vuot. Nay gate tu giu TONG DA PHAT trong Redis
    /// (gate:issued:{project}, chi tang, dung chung moi pod) va so voi tran: tran KHONG phu thuoc gate_spent_vnd nen
    /// ledger tre bao lau cung khong sao.
    ///
    /// spent_vnd (= gate_spent_vnd) chi dung khi Redis mat trang du lieu: gate khoi tao lai tong da phat tu so nay.
    /// Cong thuc tran TRUNG ProjectEscrow.TranNganSachCong — ledger van la ben chan cuoi khi chi (MoneyFlowService).
    /// Doi ten cot nen phai DROP + CREATE (CREATE OR REPLACE khong doi ten cot duoc) va cap lai quyen cho gate_reader.
    /// </summary>
    public partial class TranNganSachCong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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
                     e.gate_budget_vnd - e.gate_spent_vnd,
                     e.reserved_vnd - e.slots::bigint * (e.reward_vnd + e.platform_fee_vnd) - e.gate_spent_vnd))
            ELSE 0
       END AS remaining_vnd
FROM project_escrows e
WHERE e.allow_link_gateway;
GRANT SELECT ON v_gate_budgets TO gate_reader;");
        }
    }
}
