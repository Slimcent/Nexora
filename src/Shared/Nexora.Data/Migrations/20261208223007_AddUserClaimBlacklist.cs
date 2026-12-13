using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserClaimBlacklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserClaimBlacklist",
                columns: table => new
                {
                    Id = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    UserId = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    Claim = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    MenuId = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    CreatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserClaimBlacklist", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserClaimBlacklist_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserClaimBlacklist_Menus_MenuId",
                        column: x => x.MenuId,
                        principalTable: "Menus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserClaimBlacklist_MenuId",
                table: "UserClaimBlacklist",
                column: "MenuId");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserClaimBlacklist");
        }
    }
}
