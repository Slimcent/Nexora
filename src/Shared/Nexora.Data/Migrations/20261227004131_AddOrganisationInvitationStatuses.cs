using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrganisationInvitationStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InvitationStatuses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    IsSystemDefined = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    CreatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvitationStatuses", x => x.Id);
                });

            migrationBuilder.AddColumn<long>(
                name: "InvitationStatusId",
                table: "OrganisationInvitations",
                type: "bigint",
                nullable: true);

            // The legacy table has no status column. Refuse rows that cannot be classified safely.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [OrganisationInvitations] WHERE [RoleId] IS NULL)
                    THROW 51000, 'Organisation invitations with no selected role require an explicit backfill decision.', 1;

                IF EXISTS (SELECT 1 FROM [OrganisationInvitations] WHERE [AcceptedAt] IS NULL AND [Active] = 0)
                    THROW 51000, 'Inactive unaccepted organisation invitations require an explicit status backfill decision.', 1;

                DECLARE @now datetimeoffset = SYSUTCDATETIME();

                INSERT INTO [InvitationStatuses] ([Code], [Name], [Active], [IsSystemDefined], [CreatedAt], [UpdatedAt])
                VALUES ('PENDING', 'Pending', 1, 1, @now, @now),
                       ('ACCEPTED', 'Accepted', 1, 1, @now, @now),
                       ('DECLINED', 'Declined', 1, 1, @now, @now),
                       ('REVOKED', 'Revoked', 1, 1, @now, @now),
                       ('EXPIRED', 'Expired', 1, 1, @now, @now);
                """);

            // Deferred compilation also supports idempotent scripts against older schemas.
            migrationBuilder.Sql("""
                EXEC(N'UPDATE invitation
                SET [InvitationStatusId] = status.[Id]
                FROM [OrganisationInvitations] AS invitation
                INNER JOIN [InvitationStatuses] AS status ON status.[Code] = CASE
                    WHEN invitation.[AcceptedAt] IS NOT NULL THEN ''ACCEPTED''
                    WHEN invitation.[ExpiresAt] <= SYSUTCDATETIME() THEN ''EXPIRED''
                    ELSE ''PENDING''
                END;');
                """);

            migrationBuilder.AlterColumn<long>(
                name: "InvitationStatusId",
                table: "OrganisationInvitations",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "RoleId",
                table: "OrganisationInvitations",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(36)",
                oldUnicode: false,
                oldMaxLength: 36,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrganisationInvitations_InvitationStatusId",
                table: "OrganisationInvitations",
                column: "InvitationStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_InvitationStatuses_Code",
                table: "InvitationStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvitationStatuses_Name",
                table: "InvitationStatuses",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_OrganisationInvitations_InvitationStatuses_InvitationStatusId",
                table: "OrganisationInvitations",
                column: "InvitationStatusId",
                principalTable: "InvitationStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'IF EXISTS (
                    SELECT 1
                    FROM [OrganisationInvitations] AS invitation
                    INNER JOIN [InvitationStatuses] AS status ON status.[Id] = invitation.[InvitationStatusId]
                    WHERE NOT (
                        (status.[Code] = ''ACCEPTED'' AND invitation.[AcceptedAt] IS NOT NULL)
                        OR (status.[Code] = ''PENDING'' AND invitation.[AcceptedAt] IS NULL AND invitation.[Active] = 1)
                        OR (status.[Code] = ''EXPIRED'' AND invitation.[AcceptedAt] IS NULL AND invitation.[Active] = 1
                            AND invitation.[ExpiresAt] <= SYSUTCDATETIME())
                    )
                ) THROW 51000, ''The legacy invitation schema cannot preserve one or more invitation statuses.'', 1;');

                DELETE FROM [SeedHistory] WHERE [Code] = 'INVITATION_STATUS' AND [Version] = 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_OrganisationInvitations_InvitationStatuses_InvitationStatusId",
                table: "OrganisationInvitations");

            migrationBuilder.DropTable(
                name: "InvitationStatuses");

            migrationBuilder.DropIndex(
                name: "IX_OrganisationInvitations_InvitationStatusId",
                table: "OrganisationInvitations");

            migrationBuilder.DropColumn(
                name: "InvitationStatusId",
                table: "OrganisationInvitations");

            migrationBuilder.AlterColumn<string>(
                name: "RoleId",
                table: "OrganisationInvitations",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(36)",
                oldUnicode: false,
                oldMaxLength: 36);
        }
    }
}