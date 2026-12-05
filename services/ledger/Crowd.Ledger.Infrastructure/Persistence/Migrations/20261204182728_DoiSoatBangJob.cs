using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DoiSoatBangJob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_withdrawals_dang_chi",
                table: "withdrawals",
                column: "created_at",
                filter: "state = 'Requested'");

            migrationBuilder.CreateIndex(
                name: "ix_transfers_created_at",
                table: "transfers",
                columns: new[] { "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_accounts_ky_quy_con_tien",
                table: "accounts",
                column: "code",
                filter: "code LIKE 'escrow:%' AND balance <> 0");

            // Doi soat voi cong (kien truc 3.48): payment-svc doc cac lan chuyen VAO / RA tai khoan cong (nap tien,
            // chi tien rut) qua view nay bang role CHI DOC payment_reader — so voi ban ghi cua chinh no va voi bao cao
            // cua cong. Loc theo created_at (ix_transfers_created_at) hoac (type, reference) (ux_transfers_su_viec).
            migrationBuilder.Sql(ReaderRoles.SqlTaoRole("payment_reader"));
            migrationBuilder.Sql(@"
CREATE VIEW v_chuyen_cong AS
SELECT id,
       type,
       reference,
       CASE WHEN from_account LIKE 'gateway:%' THEN substr(from_account, 9) ELSE substr(to_account, 9) END AS provider,
       amount,
       created_at
FROM transfers
WHERE type IN ('Deposit', 'WithdrawalComplete');");
            migrationBuilder.Sql("GRANT SELECT ON v_chuyen_cong TO payment_reader;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_chuyen_cong;");

            migrationBuilder.DropIndex(
                name: "ix_withdrawals_dang_chi",
                table: "withdrawals");

            migrationBuilder.DropIndex(
                name: "ix_transfers_created_at",
                table: "transfers");

            migrationBuilder.DropIndex(
                name: "ix_accounts_ky_quy_con_tien",
                table: "accounts");
        }
    }
}
