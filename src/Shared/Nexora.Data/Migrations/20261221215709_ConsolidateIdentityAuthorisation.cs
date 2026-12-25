using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsolidateIdentityAuthorisation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.AspNetRoleClaims WHERE ClaimValue IS NULL OR DATALENGTH(ClaimValue) > 512)
                    OR EXISTS (SELECT 1 FROM dbo.AspNetUserClaims WHERE ClaimValue IS NULL OR DATALENGTH(ClaimValue) > 512)
                    THROW 51000, 'Existing Identity claim values exceed the new claim constraints. Review those records before migrating.', 1;

                IF EXISTS (SELECT 1 FROM dbo.AspNetRoleClaims GROUP BY RoleId, MenuId, ClaimType, ClaimValue HAVING COUNT(*) > 1)
                    OR EXISTS (SELECT 1 FROM dbo.AspNetUserClaims GROUP BY UserId, MenuId, ClaimType, ClaimValue HAVING COUNT(*) > 1)
                    OR EXISTS (SELECT 1 FROM dbo.UserClaimBlacklist GROUP BY UserId, OrganisationId, Claim HAVING COUNT(*) > 1)
                    THROW 51001, 'Existing claims or blacklist records conflict with the new uniqueness constraints.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.AspNetUserRoles assignment
                    JOIN dbo.AspNetRoles role ON role.Id = assignment.RoleId
                    JOIN dbo.RoleTypes roleType ON roleType.Id = role.RoleTypeId
                    JOIN dbo.AspNetUsers account ON account.Id = assignment.UserId
                    JOIN dbo.UserTypes userType ON userType.Id = account.UserTypeId
                    WHERE role.Code <> 'CUSTOMER' AND (roleType.Code <> 'PLATFORM' OR userType.Code <> 'STAFF')
                ) OR EXISTS (
                    SELECT 1 FROM dbo.AspNetUserRoles assignment
                    JOIN dbo.AspNetRoles role ON role.Id = assignment.RoleId
                    WHERE role.Code <> 'CUSTOMER'
                    GROUP BY assignment.UserId HAVING COUNT(*) > 1
                )
                    THROW 51002, 'An existing global role assignment is incompatible or ambiguous. Review platform assignments before migrating.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.OrganisationMemberships membership
                    JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
                    JOIN dbo.RoleTypes roleType ON roleType.Id = role.RoleTypeId
                    JOIN dbo.AspNetUsers account ON account.Id = membership.UserId
                    JOIN dbo.UserTypes userType ON userType.Id = account.UserTypeId
                    WHERE userType.Code <> 'CUSTOMER' OR (roleType.Code <> 'ORGANISATION' AND role.Code <> 'CUSTOMER')
                )
                    THROW 51003, 'An existing membership has an incompatible role or user type.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.AspNetUserRoles assignment
                    JOIN dbo.AspNetRoles role ON role.Id = assignment.RoleId
                    WHERE role.Code = 'CUSTOMER'
                    AND (
                        (SELECT COUNT(*) FROM dbo.OrganisationMemberships membership
                         JOIN dbo.Organisations organisation ON organisation.Id = membership.OrganisationId
                         WHERE membership.UserId = assignment.UserId AND membership.Active = 1 AND organisation.Active = 1) <> 1
                        OR NOT EXISTS (
                            SELECT 1 FROM dbo.OrganisationMemberships membership
                            JOIN dbo.Organisations organisation ON organisation.Id = membership.OrganisationId
                            JOIN dbo.AspNetRoles membershipRole ON membershipRole.Id = membership.RoleId
                            WHERE membership.UserId = assignment.UserId AND membership.Active = 1 AND organisation.Active = 1
                              AND membershipRole.Code IN ('CUSTOMER', 'ADMIN')
                        )
                    )
                )
                    THROW 51004, 'A former Customer assignment cannot be mapped to one eligible Admin membership without overriding an existing role.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.OrganisationMemberships membership
                    JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
                    JOIN dbo.Organisations organisation ON organisation.Id = membership.OrganisationId
                    WHERE role.Code = 'CUSTOMER' AND (membership.Active = 0 OR organisation.Active = 0)
                ) OR (
                    EXISTS (SELECT 1 FROM dbo.OrganisationMemberships membership
                        JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId WHERE role.Code = 'CUSTOMER')
                    AND NOT EXISTS (SELECT 1 FROM dbo.AspNetRoles role JOIN dbo.RoleTypes roleType ON roleType.Id = role.RoleTypeId
                        WHERE role.Code = 'ADMIN' AND roleType.Code = 'ORGANISATION' AND role.Active = 1 AND roleType.Active = 1)
                )
                    THROW 51005, 'A Customer membership cannot be mapped to the active Organisation Admin role.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.AspNetRoleClaims claim JOIN dbo.AspNetRoles role ON role.Id = claim.RoleId WHERE role.Code = 'CUSTOMER'
                ) OR EXISTS (
                    SELECT 1 FROM dbo.OrganisationInvitations invitation JOIN dbo.AspNetRoles role ON role.Id = invitation.RoleId WHERE role.Code = 'CUSTOMER'
                ) OR EXISTS (
                    SELECT 1 FROM dbo.OrganisationRoleClaims claim JOIN dbo.AspNetRoles role ON role.Id = claim.RoleId WHERE role.Code = 'CUSTOMER'
                )
                    THROW 51006, 'Review legacy Customer role claims or invitations before removing the role.', 1;

                IF EXISTS (SELECT 1 FROM dbo.OrganisationRoleClaims)
                    THROW 51007, 'Review legacy scoped role grants before migration. Global grants would broaden access, and direct grants would survive role changes.', 1;

                IF EXISTS (
                    SELECT 1 FROM dbo.OrganisationUserClaims claim
                    JOIN dbo.Permissions permission ON permission.Id = claim.PermissionId
                    JOIN dbo.RoleTypes roleType ON roleType.Id = permission.RoleTypeId
                    WHERE roleType.Code <> 'ORGANISATION'
                )
                    THROW 51008, 'A scoped direct claim refers to a non-Organisation permission.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_OrganisationMemberships_AspNetRoles_RoleId",
                table: "OrganisationMemberships");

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

            migrationBuilder.DropIndex(
                name: "IX_OrganisationMemberships_RoleId",
                table: "OrganisationMemberships");

            migrationBuilder.DropPrimaryKey(
                name: "PK_AspNetUserRoles",
                table: "AspNetUserRoles");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUserClaims_UserId_MenuId",
                table: "AspNetUserClaims");

            migrationBuilder.DropIndex(
                name: "IX_AspNetRoleClaims_RoleId_MenuId",
                table: "AspNetRoleClaims");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "UserClaimBlacklist",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(36)",
                oldUnicode: false,
                oldMaxLength: 36);

            migrationBuilder.AlterColumn<string>(
                name: "Claim",
                table: "UserClaimBlacklist",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                collation: "Latin1_General_100_CI_AS",
                oldClrType: typeof(string),
                oldType: "varchar(128)",
                oldUnicode: false,
                oldMaxLength: 128,
                oldCollation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "RoleId",
                table: "UserClaimBlacklist",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ClaimValue",
                table: "MenuClaims",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(128)",
                oldUnicode: false,
                oldMaxLength: 128);

            migrationBuilder.AddColumn<string>(
                name: "Id",
                table: "AspNetUserRoles",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "OrganisationMembershipId",
                table: "AspNetUserRoles",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ClaimValue",
                table: "AspNetUserClaims",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(2048)",
                oldMaxLength: 2048);

            migrationBuilder.AddColumn<string>(
                name: "OrganisationMembershipId",
                table: "AspNetUserClaims",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ClaimValue",
                table: "AspNetRoleClaims",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(2048)",
                oldMaxLength: 2048);

            migrationBuilder.Sql("""
                UPDATE dbo.AspNetUserRoles SET Id = CONVERT(varchar(36), NEWID());

                INSERT dbo.AspNetUserRoles (Id, UserId, RoleId, OrganisationMembershipId, Active, CreatedAt, UpdatedAt, CreatedBy, UpdatedBy)
                SELECT CONVERT(varchar(36), NEWID()), membership.UserId,
                    CASE WHEN role.Code = 'CUSTOMER' THEN admin.Id ELSE membership.RoleId END,
                    membership.Id, membership.Active, membership.CreatedAt, membership.UpdatedAt, membership.CreatedBy, membership.UpdatedBy
                FROM dbo.OrganisationMemberships membership
                JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
                LEFT JOIN dbo.AspNetRoles admin ON admin.Code = 'ADMIN';

                INSERT dbo.AspNetUserClaims (UserId, OrganisationMembershipId, MenuId, ClaimType, ClaimValue, Active, CreatedAt, UpdatedAt, CreatedBy, UpdatedBy)
                SELECT membership.UserId, membership.Id, NULL, 'permission', permission.ClaimValue,
                    CASE WHEN claim.Active = 1 AND permission.Active = 1 THEN 1 ELSE 0 END,
                    claim.CreatedAt, claim.UpdatedAt, claim.CreatedBy, claim.UpdatedBy
                FROM dbo.OrganisationUserClaims claim
                JOIN dbo.OrganisationMemberships membership ON membership.Id = claim.OrganisationMembershipId
                JOIN dbo.Permissions permission ON permission.Id = claim.PermissionId;

                DELETE assignment FROM dbo.AspNetUserRoles assignment
                    JOIN dbo.AspNetRoles role ON role.Id = assignment.RoleId WHERE role.Code = 'CUSTOMER';
                """);

            migrationBuilder.DropTable(
                name: "OrganisationRoleClaims");

            migrationBuilder.DropTable(
                name: "OrganisationUserClaims");

            migrationBuilder.DropTable(
                name: "Permissions");

            migrationBuilder.DropColumn(
                name: "RoleId",
                table: "OrganisationMemberships");

            migrationBuilder.Sql("DELETE FROM dbo.AspNetRoles WHERE Code = 'CUSTOMER';");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_OrganisationMemberships_Id_UserId",
                table: "OrganisationMemberships",
                columns: new[] { "Id", "UserId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_AspNetUserRoles",
                table: "AspNetUserRoles",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_OrganisationId",
                table: "UserClaimBlacklist",
                column: "OrganisationId");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_RoleId",
                table: "UserClaimBlacklist",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_UserId_OrganisationId_RoleId_Claim",
                table: "UserClaimBlacklist",
                columns: new[] { "UserId", "OrganisationId", "RoleId", "Claim" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserClaimBlacklist_ValidScope",
                table: "UserClaimBlacklist",
                sql: "(\r\n    ([UserId] IS NOT NULL AND [RoleId] IS NULL)\r\n    OR\r\n    ([UserId] IS NULL AND [OrganisationId] IS NOT NULL)\r\n)");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_OrganisationMembershipId",
                table: "AspNetUserRoles",
                column: "OrganisationMembershipId",
                unique: true,
                filter: "[OrganisationMembershipId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_OrganisationMembershipId_UserId",
                table: "AspNetUserRoles",
                columns: new[] { "OrganisationMembershipId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_UserId",
                table: "AspNetUserRoles",
                column: "UserId",
                unique: true,
                filter: "[OrganisationMembershipId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_OrganisationMembershipId_UserId",
                table: "AspNetUserClaims",
                columns: new[] { "OrganisationMembershipId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId_OrganisationMembershipId_MenuId_ClaimType_ClaimValue",
                table: "AspNetUserClaims",
                columns: new[] { "UserId", "OrganisationMembershipId", "MenuId", "ClaimType", "ClaimValue" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId_MenuId_ClaimType_ClaimValue",
                table: "AspNetRoleClaims",
                columns: new[] { "RoleId", "MenuId", "ClaimType", "ClaimValue" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUserClaims_OrganisationMemberships_OrganisationMembershipId_UserId",
                table: "AspNetUserClaims",
                columns: new[] { "OrganisationMembershipId", "UserId" },
                principalTable: "OrganisationMemberships",
                principalColumns: new[] { "Id", "UserId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUserRoles_OrganisationMemberships_OrganisationMembershipId_UserId",
                table: "AspNetUserRoles",
                columns: new[] { "OrganisationMembershipId", "UserId" },
                principalTable: "OrganisationMemberships",
                principalColumns: new[] { "Id", "UserId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserClaimBlacklist_AspNetRoles_RoleId",
                table: "UserClaimBlacklist",
                column: "RoleId",
                principalTable: "AspNetRoles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Restore the pre-migration database backup to reverse the authorization data transition.");
        }
    }
}
