using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Admin.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BoNhatKyAuditVaThongKeNgay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Kien truc 3.56: nhat ky audit thay bang LICH SU REQUEST tren ClickHouse (database request_log); thong ke tong
            // quan hoi thang service chu qua gRPC (bo bang dem stats_daily va dau vet audit_counted). Bo ca trigger chi-ghi-them
            // (DROP TABLE tu bo trigger, ham thi khong) va hai setting cua nhat ky.
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS tg_audit_events_cam_truncate ON audit_events;
DROP TRIGGER IF EXISTS tg_audit_events_chi_ghi_them ON audit_events;
DROP FUNCTION IF EXISTS audit_cam_truncate();
DROP FUNCTION IF EXISTS audit_chi_ghi_them();
DELETE FROM settings WHERE key IN ('admin.audit_excluded_types', 'admin.audit_retention_days');");

            migrationBuilder.DropTable(
                name: "audit_counted");

            migrationBuilder.DropTable(
                name: "audit_events");

            migrationBuilder.DropTable(
                name: "stats_daily");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_counted",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_counted", x => x.event_id);
                });

            migrationBuilder.CreateTable(
                name: "audit_events",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    causation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    producer = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.event_id);
                });

            migrationBuilder.CreateTable(
                name: "stats_daily",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    amount_vnd = table.Column<long>(type: "bigint", nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false),
                    fee_vnd = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stats_daily", x => new { x.day, x.event_type });
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_counted_thoi_diem",
                table: "audit_counted",
                column: "seen_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_correlation",
                table: "audit_events",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_loai",
                table: "audit_events",
                columns: new[] { "event_type", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_nguoi_lam",
                table: "audit_events",
                columns: new[] { "actor_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_thoi_gian",
                table: "audit_events",
                column: "occurred_at");
        }
    }
}
