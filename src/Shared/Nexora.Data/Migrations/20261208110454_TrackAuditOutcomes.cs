using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class TrackAuditOutcomes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Active",
                table: "AuditOutcomes",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "AuditOutcomes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedBy",
                table: "AuditOutcomes",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "AuditOutcomes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedBy",
                table: "AuditOutcomes",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.Sql("""
                DECLARE @utcNow datetime2 = SYSUTCDATETIME();
                UPDATE [AuditOutcomes]
                SET [Active] = 1, [CreatedAt] = @utcNow, [UpdatedAt] = @utcNow;
                """);

            migrationBuilder.AlterColumn<bool>(
                name: "Active",
                table: "AuditOutcomes",
                type: "bit",
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "bit",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                table: "AuditOutcomes",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "UpdatedAt",
                table: "AuditOutcomes",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Active",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                table: "AuditOutcomes");
        }
    }
}
