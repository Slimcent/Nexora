using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class DecoupleMenuClaimAssociations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClaimValue",
                table: "MenuClaims",
                type: "varchar(128)",
                unicode: false,
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RoleTypeId",
                table: "MenuClaims",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'
                    UPDATE claim
                    SET claim.ClaimValue = permission.Code,
                        claim.RoleTypeId = permission.RoleTypeId
                    FROM dbo.MenuClaims AS claim
                    INNER JOIN dbo.Permissions AS permission ON permission.Id = claim.PermissionId;

                    IF EXISTS (SELECT 1 FROM dbo.MenuClaims WHERE ClaimValue IS NULL OR RoleTypeId IS NULL)
                        THROW 51000, ''A menu claim could not be matched to its existing permission.'', 1;

                    IF EXISTS (
                        SELECT 1 FROM dbo.MenuClaims
                        GROUP BY MenuId, RoleTypeId, ClaimValue
                        HAVING COUNT(*) > 1
                    )
                        THROW 51001, ''Duplicate menu claim associations prevent the new unique index.'', 1;
                ');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "ClaimValue",
                table: "MenuClaims",
                type: "varchar(128)",
                unicode: false,
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(128)",
                oldUnicode: false,
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.AlterColumn<long>(
                name: "RoleTypeId",
                table: "MenuClaims",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);


            migrationBuilder.DropForeignKey(
                name: "FK_MenuClaims_Permissions_PermissionId",
                table: "MenuClaims");

            migrationBuilder.DropForeignKey(
                name: "FK_Menus_RoleTypes_RoleTypeId",
                table: "Menus");

            migrationBuilder.DropIndex(
                name: "IX_Menus_ParentMenuId",
                table: "Menus");

            migrationBuilder.DropIndex(
                name: "IX_Menus_RoleTypeId_ParentMenuId_OrderId",
                table: "Menus");

            migrationBuilder.DropIndex(
                name: "IX_MenuClaims_MenuId_PermissionId",
                table: "MenuClaims");

            migrationBuilder.DropIndex(
                name: "IX_MenuClaims_PermissionId",
                table: "MenuClaims");

            migrationBuilder.DropColumn(
                name: "RoleTypeId",
                table: "Menus");

            migrationBuilder.DropColumn(
                name: "PermissionId",
                table: "MenuClaims");

            migrationBuilder.CreateIndex(
                name: "IX_Menus_ParentMenuId_OrderId",
                table: "Menus",
                columns: new[] { "ParentMenuId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuClaims_MenuId_RoleTypeId_ClaimValue",
                table: "MenuClaims",
                columns: new[] { "MenuId", "RoleTypeId", "ClaimValue" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuClaims_RoleTypeId",
                table: "MenuClaims",
                column: "RoleTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_MenuClaims_RoleTypes_RoleTypeId",
                table: "MenuClaims",
                column: "RoleTypeId",
                principalTable: "RoleTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException(
                "Restore a pre-migration backup to recover the original menu role types and permission links.");
        }
    }
}
