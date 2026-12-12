using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Identity.Api.Properties.Persistence.Migrations
{
    /// <summary>
    /// Kien truc 3.32: view v_user_status (nguoi dung dang bi khoa hay khong, ly do, luc khoa) cho payment-svc
    /// (role payment_reader chi SELECT view nay) — man chi tien cua admin hien trang thai tai khoan nguoi rut.
    /// is_locked = blocked_at IS NOT NULL de loc "chi tai khoan bi khoa" dung chi muc mot phan ix_users_bi_khoa.
    /// </summary>
    public partial class ViewTrangThaiNguoiDung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ReaderRoles.SqlTaoRole("payment_reader"));
            migrationBuilder.Sql(@"
CREATE VIEW v_user_status AS
SELECT u.id AS user_id,
       (u.blocked_at IS NOT NULL) AS is_locked,
       u.blocked_reason AS lock_reason,
       u.blocked_at AS locked_at
FROM users u;");
            migrationBuilder.Sql("GRANT SELECT ON v_user_status TO payment_reader;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_user_status;");
        }
    }
}
