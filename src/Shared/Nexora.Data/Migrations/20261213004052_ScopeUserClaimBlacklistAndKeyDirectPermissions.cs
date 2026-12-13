using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScopeUserClaimBlacklistAndKeyDirectPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim",
                table: "UserClaimBlacklist");

            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim_MenuId",
                table: "UserClaimBlacklist");

            migrationBuilder.AddColumn<string>(
                name: "OrganisationId",
                table: "UserClaimBlacklist",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Id",
                table: "OrganisationUserPermissions",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'UPDATE [OrganisationUserPermissions]
                    SET [Id] = CONVERT(varchar(36), NEWID())
                    WHERE [Id] IS NULL;');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                table: "OrganisationUserPermissions",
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
                name: "PK_OrganisationUserPermissions",
                table: "OrganisationUserPermissions");

            migrationBuilder.AddPrimaryKey(
                name: "PK_OrganisationUserPermissions",
                table: "OrganisationUserPermissions",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_OrganisationId_UserId_Claim",
                table: "UserClaimBlacklist",
                columns: new[] { "OrganisationId", "UserId", "Claim" },
                unique: true,
                filter: "[OrganisationId] IS NOT NULL AND [MenuId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_OrganisationId_UserId_Claim_MenuId",
                table: "UserClaimBlacklist",
                columns: new[] { "OrganisationId", "UserId", "Claim", "MenuId" },
                unique: true,
                filter: "[OrganisationId] IS NOT NULL AND [MenuId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim",
                table: "UserClaimBlacklist",
                columns: new[] { "UserId", "Claim" },
                unique: true,
                filter: "[OrganisationId] IS NULL AND [MenuId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim_MenuId",
                table: "UserClaimBlacklist",
                columns: new[] { "UserId", "Claim", "MenuId" },
                unique: true,
                filter: "[OrganisationId] IS NULL AND [MenuId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrganisationUserPermissions_OrganisationMembershipId_PermissionId",
                table: "OrganisationUserPermissions",
                columns: new[] { "OrganisationMembershipId", "PermissionId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_UserClaimBlacklist_Organisations_OrganisationId",
                table: "UserClaimBlacklist",
                column: "OrganisationId",
                principalTable: "Organisations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'IF EXISTS (SELECT 1 FROM [UserClaimBlacklist] WHERE [OrganisationId] IS NOT NULL)
                    THROW 51002, ''Organisation blacklist scope cannot be discarded by a downgrade.'', 1;');
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_UserClaimBlacklist_Organisations_OrganisationId",
                table: "UserClaimBlacklist");

            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_OrganisationId_UserId_Claim",
                table: "UserClaimBlacklist");

            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_OrganisationId_UserId_Claim_MenuId",
                table: "UserClaimBlacklist");

            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim",
                table: "UserClaimBlacklist");

            migrationBuilder.DropIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim_MenuId",
                table: "UserClaimBlacklist");

            migrationBuilder.DropPrimaryKey(
                name: "PK_OrganisationUserPermissions",
                table: "OrganisationUserPermissions");

            migrationBuilder.DropIndex(
                name: "IX_OrganisationUserPermissions_OrganisationMembershipId_PermissionId",
                table: "OrganisationUserPermissions");

            migrationBuilder.DropColumn(
                name: "OrganisationId",
                table: "UserClaimBlacklist");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "OrganisationUserPermissions");

            migrationBuilder.AddPrimaryKey(
                name: "PK_OrganisationUserPermissions",
                table: "OrganisationUserPermissions",
                columns: new[] { "OrganisationMembershipId", "PermissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim",
                table: "UserClaimBlacklist",
                columns: new[] { "UserId", "Claim" },
                unique: true,
                filter: "[MenuId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_UserId_Claim_MenuId",
                table: "UserClaimBlacklist",
                columns: new[] { "UserId", "Claim", "MenuId" },
                unique: true,
                filter: "[MenuId] IS NOT NULL");
        }
    }
}
