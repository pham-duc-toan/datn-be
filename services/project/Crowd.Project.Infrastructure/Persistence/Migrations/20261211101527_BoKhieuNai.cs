using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crowd.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BoKhieuNai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_project_collections_cho_chot",
                table: "project_collections");

            migrationBuilder.DropIndex(
                name: "ix_attempts_chap_nhan",
                table: "attempts");

            migrationBuilder.DropIndex(
                name: "ix_attempts_khieu_nai",
                table: "attempts");

            migrationBuilder.DropIndex(
                name: "ix_attempts_khieu_nai_mo",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appeal_deadline",
                table: "project_collections");

            migrationBuilder.DropColumn(
                name: "appeal_message",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appeal_note",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appeal_resolved_at",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appeal_resolved_by",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appeal_state",
                table: "attempts");

            migrationBuilder.DropColumn(
                name: "appealed_at",
                table: "attempts");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_chap_nhan",
                table: "attempts",
                column: "labeler_id",
                filter: "passed = true");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_attempts_chap_nhan",
                table: "attempts");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "appeal_deadline",
                table: "project_collections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "appeal_message",
                table: "attempts",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "appeal_note",
                table: "attempts",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "appeal_resolved_at",
                table: "attempts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "appeal_resolved_by",
                table: "attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "appeal_state",
                table: "attempts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "appealed_at",
                table: "attempts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_collections_cho_chot",
                table: "project_collections",
                column: "appeal_deadline",
                filter: "graded_at IS NOT NULL AND settled_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_chap_nhan",
                table: "attempts",
                column: "labeler_id",
                filter: "passed = true OR appeal_state = 'Accepted'");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_khieu_nai",
                table: "attempts",
                column: "appealed_at",
                filter: "appealed_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_khieu_nai_mo",
                table: "attempts",
                column: "appealed_at",
                filter: "appeal_state = 'Open'");
        }
    }
}
