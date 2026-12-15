using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameOrganisationPermissionTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(name: "OrganisationRolePermissions", newName: "OrganisationRoleClaims");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.PK_OrganisationRolePermissions', N'PK_OrganisationRoleClaims', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRolePermissions_AspNetRoles_RoleId', N'FK_OrganisationRoleClaims_AspNetRoles_RoleId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRolePermissions_Organisations_OrganisationId', N'FK_OrganisationRoleClaims_Organisations_OrganisationId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRolePermissions_Permissions_PermissionId', N'FK_OrganisationRoleClaims_Permissions_PermissionId', N'OBJECT';");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRolePermissions_OrganisationId_RoleId_PermissionId", table: "OrganisationRoleClaims", newName: "IX_OrganisationRoleClaims_OrganisationId_RoleId_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRolePermissions_PermissionId", table: "OrganisationRoleClaims", newName: "IX_OrganisationRoleClaims_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRolePermissions_RoleId", table: "OrganisationRoleClaims", newName: "IX_OrganisationRoleClaims_RoleId");

            migrationBuilder.RenameTable(name: "OrganisationUserPermissions", newName: "OrganisationUserClaims");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.PK_OrganisationUserPermissions', N'PK_OrganisationUserClaims', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationUserPermissions_OrganisationMemberships_OrganisationMembershipId', N'FK_OrganisationUserClaims_OrganisationMemberships_OrganisationMembershipId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationUserPermissions_Permissions_PermissionId', N'FK_OrganisationUserClaims_Permissions_PermissionId', N'OBJECT';");
            migrationBuilder.RenameIndex(name: "IX_OrganisationUserPermissions_OrganisationMembershipId_PermissionId", table: "OrganisationUserClaims", newName: "IX_OrganisationUserClaims_OrganisationMembershipId_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationUserPermissions_PermissionId", table: "OrganisationUserClaims", newName: "IX_OrganisationUserClaims_PermissionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(name: "OrganisationRoleClaims", newName: "OrganisationRolePermissions");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.PK_OrganisationRoleClaims', N'PK_OrganisationRolePermissions', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRoleClaims_AspNetRoles_RoleId', N'FK_OrganisationRolePermissions_AspNetRoles_RoleId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRoleClaims_Organisations_OrganisationId', N'FK_OrganisationRolePermissions_Organisations_OrganisationId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationRoleClaims_Permissions_PermissionId', N'FK_OrganisationRolePermissions_Permissions_PermissionId', N'OBJECT';");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRoleClaims_OrganisationId_RoleId_PermissionId", table: "OrganisationRolePermissions", newName: "IX_OrganisationRolePermissions_OrganisationId_RoleId_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRoleClaims_PermissionId", table: "OrganisationRolePermissions", newName: "IX_OrganisationRolePermissions_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationRoleClaims_RoleId", table: "OrganisationRolePermissions", newName: "IX_OrganisationRolePermissions_RoleId");

            migrationBuilder.RenameTable(name: "OrganisationUserClaims", newName: "OrganisationUserPermissions");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.PK_OrganisationUserClaims', N'PK_OrganisationUserPermissions', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationUserClaims_OrganisationMemberships_OrganisationMembershipId', N'FK_OrganisationUserPermissions_OrganisationMemberships_OrganisationMembershipId', N'OBJECT';");
            migrationBuilder.Sql("EXEC sp_rename N'dbo.FK_OrganisationUserClaims_Permissions_PermissionId', N'FK_OrganisationUserPermissions_Permissions_PermissionId', N'OBJECT';");
            migrationBuilder.RenameIndex(name: "IX_OrganisationUserClaims_OrganisationMembershipId_PermissionId", table: "OrganisationUserPermissions", newName: "IX_OrganisationUserPermissions_OrganisationMembershipId_PermissionId");
            migrationBuilder.RenameIndex(name: "IX_OrganisationUserClaims_PermissionId", table: "OrganisationUserPermissions", newName: "IX_OrganisationUserPermissions_PermissionId");
        }
    }
}
