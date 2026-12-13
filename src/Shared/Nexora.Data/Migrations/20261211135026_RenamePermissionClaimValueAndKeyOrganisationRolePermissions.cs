using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenamePermissionClaimValueAndKeyOrganisationRolePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Code",
                table: "Permissions",
                newName: "ClaimValue");

            migrationBuilder.RenameIndex(
                name: "IX_Permissions_Code",
                table: "Permissions",
                newName: "IX_Permissions_ClaimValue");

            migrationBuilder.AddColumn<string>(
                name: "Id",
                table: "OrganisationRolePermissions",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'UPDATE [OrganisationRolePermissions]
                    SET [Id] = CONVERT(varchar(36), NEWID())
                    WHERE [Id] IS NULL;');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                table: "OrganisationRolePermissions",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(36)",
                oldUnicode: false,
                oldMaxLength: 36,
                oldNullable: true);

            migrationBuilder.DropPrimaryKey(
                name: "PK_OrganisationRolePermissions",
                table: "OrganisationRolePermissions");

            migrationBuilder.AddPrimaryKey(
                name: "PK_OrganisationRolePermissions",
                table: "OrganisationRolePermissions",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_OrganisationRolePermissions_OrganisationId_RoleId_PermissionId",
                table: "OrganisationRolePermissions",
                columns: new[] { "OrganisationId", "RoleId", "PermissionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_OrganisationRolePermissions",
                table: "OrganisationRolePermissions");

            migrationBuilder.DropIndex(
                name: "IX_OrganisationRolePermissions_OrganisationId_RoleId_PermissionId",
                table: "OrganisationRolePermissions");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "OrganisationRolePermissions");

            migrationBuilder.RenameColumn(
                name: "ClaimValue",
                table: "Permissions",
                newName: "Code");

            migrationBuilder.RenameIndex(
                name: "IX_Permissions_ClaimValue",
                table: "Permissions",
                newName: "IX_Permissions_Code");

            migrationBuilder.AddPrimaryKey(
                name: "PK_OrganisationRolePermissions",
                table: "OrganisationRolePermissions",
                columns: new[] { "OrganisationId", "RoleId", "PermissionId" });
        }
    }
}
