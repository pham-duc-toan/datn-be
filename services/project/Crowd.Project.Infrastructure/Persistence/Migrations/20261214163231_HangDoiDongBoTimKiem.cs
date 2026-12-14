using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Hang doi dong bo index tim kiem (kien truc 3.62): project-svc la noi DUY NHAT ghi Elasticsearch; moi lan du an / dot
    /// thu bai doi, ProjectDbContext.SaveChanges chen mot dong vao search_sync_queue CUNG transaction, worker doc hang doi roi ghi _bulk.
    /// KHONG co khoa ngoai toi projects (du an bi xoa van phai xu ly de xoa tai lieu khoi index).
    /// Chi muc ix_search_sync_queue_den_han la chi muc BIEU THUC (EF khong khai duoc): worker nhan toi da 500 dong den han theo
    /// ORDER BY coalesce(next_attempt_at, '-infinity'), changed_at — doc dung o 500 dong, khong quet bang.
    /// </summary>
    public partial class HangDoiDongBoTimKiem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "search_sync_queue",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_search_sync_queue", x => x.project_id);
                });

            migrationBuilder.Sql(
                "CREATE INDEX ix_search_sync_queue_den_han ON search_sync_queue "
                + "((coalesce(next_attempt_at, '-infinity'::timestamptz)), changed_at);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "search_sync_queue");
        }
    }
}
