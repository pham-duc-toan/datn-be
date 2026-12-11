using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Crowd.Reco.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HoSoMotDong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "labeler_affinity");

            migrationBuilder.CreateTable(
                name: "labeler_profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counters = table.Column<byte[]>(type: "bytea", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_labeler_profile", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "tag_dictionary",
                columns: table => new
                {
                    idx = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    merged_into = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tag_dictionary", x => x.idx);
                    table.CheckConstraint("ck_tag_dictionary_uint16", "idx BETWEEN 1 AND 65535");
                });

            migrationBuilder.CreateIndex(
                name: "ux_tag_dictionary_kind_code",
                table: "tag_dictionary",
                columns: new[] { "kind", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "labeler_profile");

            migrationBuilder.DropTable(
                name: "tag_dictionary");

            migrationBuilder.CreateTable(
                name: "labeler_affinity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tag_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    a = table.Column<double>(type: "double precision", nullable: false),
                    b = table.Column<double>(type: "double precision", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_labeler_affinity", x => new { x.user_id, x.tag_kind, x.tag_code });
                });
        }
    }
}
