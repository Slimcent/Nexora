using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLookupCodesAndGender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "UserTypes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "SubscriptionStatuses",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "RoleTypes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "QrCodeTypes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "PaymentStatuses",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "InvoiceStatuses",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "AuditOutcomes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<long>(
                name: "GenderId",
                table: "AspNetUsers",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "AspNetRoles",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.CreateTable(
                name: "Genders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    CreatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Genders", x => x.Id);
                    table.CheckConstraint("CK_Genders_Code", "LEN(LTRIM(RTRIM([Code]))) > 0");
                });

            migrationBuilder.Sql("""
                UPDATE [AspNetRoles]
                SET [Code] = CASE UPPER([NormalizedName])
                    WHEN N'SUPERADMIN' THEN 'SUPER_ADMIN'
                    WHEN N'SUPPORT' THEN 'SUPPORT'
                    WHEN N'OWNER' THEN 'OWNER'
                    WHEN N'ADMIN' THEN 'ADMIN'
                    WHEN N'MEMBER' THEN 'MEMBER'
                    ELSE CONCAT('LEGACY_', UPPER([Id]))
                END;
                """);

            migrationBuilder.UpdateData(
                table: "AuditOutcomes",
                keyColumn: "Id",
                keyValue: 1,
                column: "Code",
                value: "SUCCESS");

            migrationBuilder.UpdateData(
                table: "AuditOutcomes",
                keyColumn: "Id",
                keyValue: 2,
                column: "Code",
                value: "FAILED");

            migrationBuilder.UpdateData(
                table: "AuditOutcomes",
                keyColumn: "Id",
                keyValue: 3,
                column: "Code",
                value: "DENIED");

            migrationBuilder.UpdateData(
                table: "InvoiceStatuses",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "OPEN");

            migrationBuilder.UpdateData(
                table: "InvoiceStatuses",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "PAID");

            migrationBuilder.UpdateData(
                table: "InvoiceStatuses",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Code",
                value: "VOID");

            migrationBuilder.UpdateData(
                table: "PaymentStatuses",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "PENDING");

            migrationBuilder.UpdateData(
                table: "PaymentStatuses",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "SUCCEEDED");

            migrationBuilder.UpdateData(
                table: "PaymentStatuses",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Code",
                value: "FAILED");

            migrationBuilder.UpdateData(
                table: "QrCodeTypes",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "STATIC");

            migrationBuilder.UpdateData(
                table: "QrCodeTypes",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "DYNAMIC");

            migrationBuilder.UpdateData(
                table: "RoleTypes",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "PLATFORM");

            migrationBuilder.UpdateData(
                table: "RoleTypes",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "ORGANISATION");

            migrationBuilder.UpdateData(
                table: "SubscriptionStatuses",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "TRIAL");

            migrationBuilder.UpdateData(
                table: "SubscriptionStatuses",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "ACTIVE");

            migrationBuilder.UpdateData(
                table: "SubscriptionStatuses",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Code",
                value: "PAST_DUE");

            migrationBuilder.UpdateData(
                table: "SubscriptionStatuses",
                keyColumn: "Id",
                keyValue: 4L,
                column: "Code",
                value: "CANCELLED");

            migrationBuilder.UpdateData(
                table: "SubscriptionStatuses",
                keyColumn: "Id",
                keyValue: 5L,
                column: "Code",
                value: "EXPIRED");

            migrationBuilder.UpdateData(
                table: "UserTypes",
                keyColumn: "Id",
                keyValue: 1L,
                column: "Code",
                value: "STAFF");

            migrationBuilder.UpdateData(
                table: "UserTypes",
                keyColumn: "Id",
                keyValue: 2L,
                column: "Code",
                value: "CUSTOMER");

            string[] lookupTables =
            [
                "UserTypes", "SubscriptionStatuses", "RoleTypes", "QrCodeTypes",
                "PaymentStatuses", "InvoiceStatuses", "AuditOutcomes", "AspNetRoles"
            ];

            foreach (string table in lookupTables)
            {
                if (table != "AspNetRoles")
                {
                    migrationBuilder.Sql($"UPDATE [{table}] SET [Code] = CONCAT('LEGACY_', [Id]) WHERE [Code] IS NULL;");
                }

                migrationBuilder.AlterColumn<string>(
                    name: "Code",
                    table: table,
                    type: "varchar(64)",
                    unicode: false,
                    maxLength: 64,
                    nullable: false,
                    collation: "Latin1_General_100_CI_AS",
                    oldClrType: typeof(string),
                    oldType: "varchar(64)",
                    oldUnicode: false,
                    oldMaxLength: 64,
                    oldNullable: true,
                    oldCollation: "Latin1_General_100_CI_AS");
            }

            migrationBuilder.CreateIndex(
                name: "IX_UserTypes_Code",
                table: "UserTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionStatuses_Code",
                table: "SubscriptionStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoleTypes_Code",
                table: "RoleTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QrCodeTypes_Code",
                table: "QrCodeTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentStatuses_Code",
                table: "PaymentStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceStatuses_Code",
                table: "InvoiceStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditOutcomes_Code",
                table: "AuditOutcomes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_GenderId",
                table: "AspNetUsers",
                column: "GenderId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoles_Code",
                table: "AspNetRoles",
                column: "Code",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AspNetRoles_Code",
                table: "AspNetRoles",
                sql: "LEN(LTRIM(RTRIM([Code]))) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Genders_Code",
                table: "Genders",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Genders_GenderId",
                table: "AspNetUsers",
                column: "GenderId",
                principalTable: "Genders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Genders_GenderId",
                table: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "Genders");

            migrationBuilder.DropIndex(
                name: "IX_UserTypes_Code",
                table: "UserTypes");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionStatuses_Code",
                table: "SubscriptionStatuses");

            migrationBuilder.DropIndex(
                name: "IX_RoleTypes_Code",
                table: "RoleTypes");

            migrationBuilder.DropIndex(
                name: "IX_QrCodeTypes_Code",
                table: "QrCodeTypes");

            migrationBuilder.DropIndex(
                name: "IX_PaymentStatuses_Code",
                table: "PaymentStatuses");

            migrationBuilder.DropIndex(
                name: "IX_InvoiceStatuses_Code",
                table: "InvoiceStatuses");

            migrationBuilder.DropIndex(
                name: "IX_AuditOutcomes_Code",
                table: "AuditOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_GenderId",
                table: "AspNetUsers");

            migrationBuilder.DropIndex(
                name: "IX_AspNetRoles_Code",
                table: "AspNetRoles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AspNetRoles_Code",
                table: "AspNetRoles");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "UserTypes");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "SubscriptionStatuses");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "RoleTypes");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "QrCodeTypes");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "PaymentStatuses");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "InvoiceStatuses");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "GenderId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "AspNetRoles");
        }
    }
}
