using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProtectSystemLookups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "UserTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "SubscriptionStatuses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "RoleTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "QrCodeTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "PaymentStatuses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "InvoiceStatuses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "Genders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "AuditOutcomes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemDefined",
                table: "AspNetRoles",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE [AspNetRoles] SET [IsSystemDefined] = 1 WHERE [Code] IN ('SUPER_ADMIN', 'SUPPORT', 'OWNER', 'ADMIN', 'MEMBER');
                UPDATE [AuditOutcomes] SET [IsSystemDefined] = 1 WHERE [Code] IN ('SUCCESS', 'FAILED', 'DENIED');
                UPDATE [Genders] SET [IsSystemDefined] = 1 WHERE [Code] IN ('MALE', 'FEMALE');
                UPDATE [InvoiceStatuses] SET [IsSystemDefined] = 1 WHERE [Code] IN ('OPEN', 'PAID', 'VOID');
                UPDATE [PaymentStatuses] SET [IsSystemDefined] = 1 WHERE [Code] IN ('PENDING', 'SUCCEEDED', 'FAILED');
                UPDATE [QrCodeTypes] SET [IsSystemDefined] = 1 WHERE [Code] IN ('STATIC', 'DYNAMIC');
                UPDATE [RoleTypes] SET [IsSystemDefined] = 1 WHERE [Code] IN ('PLATFORM', 'ORGANISATION');
                UPDATE [SubscriptionStatuses] SET [IsSystemDefined] = 1 WHERE [Code] IN ('TRIAL', 'ACTIVE', 'PAST_DUE', 'CANCELLED', 'EXPIRED');
                UPDATE [UserTypes] SET [IsSystemDefined] = 1 WHERE [Code] IN ('STAFF', 'CUSTOMER');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "UserTypes");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "SubscriptionStatuses");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "RoleTypes");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "QrCodeTypes");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "PaymentStatuses");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "InvoiceStatuses");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "Genders");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "AuditOutcomes");

            migrationBuilder.DropColumn(
                name: "IsSystemDefined",
                table: "AspNetRoles");
        }
    }
}
