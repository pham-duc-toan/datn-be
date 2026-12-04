using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Crowd.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SoCaiChuyenKhoan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "transfers",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    from_account = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    to_account = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfers", x => x.id);
                    table.CheckConstraint("ck_transfers_amount_duong", "amount > 0");
                    table.CheckConstraint("ck_transfers_khac_tai_khoan", "from_account <> to_account");
                });

            migrationBuilder.CreateIndex(
                name: "ix_transfers_from",
                table: "transfers",
                columns: new[] { "from_account", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_transfers_to",
                table: "transfers",
                columns: new[] { "to_account", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_transfers_su_viec",
                table: "transfers",
                columns: new[] { "type", "reference", "from_account", "to_account" },
                unique: true);

            // So cai chi duoc THEM: dung lai ham ledger_cam_sua() cua migration KhoiTao.
            migrationBuilder.Sql(@"
CREATE TRIGGER tg_transfers_cam_sua BEFORE UPDATE OR DELETE ON transfers
    FOR EACH ROW EXECUTE FUNCTION ledger_cam_sua();
CREATE TRIGGER tg_transfers_cam_truncate BEFORE TRUNCATE ON transfers
    FOR EACH STATEMENT EXECUTE FUNCTION ledger_cam_sua();
");

            // Chuyen du lieu cu: moi but toan cua code cu co DUNG MOT dong am (mot nguon -> nhieu dich:
            // thuong bai dat, xin rut, lo cong link) hoac DUNG MOT dong duong (nhieu nguon -> mot dich:
            // dao rut) -> tach duoc thanh cac lan chuyen nguon -> dich. But toan khong tach duoc thi dung
            // migration (khong doan). So du accounts giu nguyen: tong vao - ra cua moi tai khoan khong doi.
            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM journal_entries e
        WHERE (SELECT count(*) FROM journal_lines l WHERE l.entry_id = e.id AND l.amount < 0) <> 1
          AND (SELECT count(*) FROM journal_lines l WHERE l.entry_id = e.id AND l.amount > 0) <> 1
    ) THEN
        RAISE EXCEPTION 'Co but toan nhieu nguon va nhieu dich - khong tach thanh lan chuyen duoc';
    END IF;
END $$;

INSERT INTO transfers (type, reference, from_account, to_account, amount, created_at)
SELECT e.type, e.reference, n.account_code, d.account_code,
       CASE WHEN (SELECT count(*) FROM journal_lines x WHERE x.entry_id = e.id AND x.amount < 0) = 1
            THEN d.amount ELSE -n.amount END,
       e.created_at
FROM journal_entries e
JOIN journal_lines n ON n.entry_id = e.id AND n.amount < 0
JOIN journal_lines d ON d.entry_id = e.id AND d.amount > 0
ORDER BY e.seq, n.id, d.id;
");

            migrationBuilder.DropTable(
                name: "invoice_counters");

            migrationBuilder.DropTable(
                name: "journal_lines");

            migrationBuilder.DropTable(
                name: "journal_entries");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Chi dung lai cau truc cu (bang rong): du lieu khong chuyen nguoc ve but toan.
            migrationBuilder.DropTable(
                name: "transfers");

            migrationBuilder.CreateTable(
                name: "invoice_counters",
                columns: table => new
                {
                    year = table.Column<int>(type: "integer", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_counters", x => x.year);
                });

            migrationBuilder.CreateTable(
                name: "journal_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    prev_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    seq = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "journal_lines",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    account_code = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_lines", x => x.id);
                    table.CheckConstraint("ck_journal_lines_amount_khac_0", "amount <> 0");
                    table.ForeignKey(
                        name: "FK_journal_lines_journal_entries_entry_id",
                        column: x => x.entry_id,
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_journal_seq",
                table: "journal_entries",
                column: "seq",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_journal_type_reference",
                table: "journal_entries",
                columns: new[] { "type", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_journal_lines_account",
                table: "journal_lines",
                column: "account_code");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_entry_id",
                table: "journal_lines",
                column: "entry_id");
        }
    }
}
