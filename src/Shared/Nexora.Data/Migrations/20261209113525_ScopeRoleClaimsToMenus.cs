using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScopeRoleClaimsToMenus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims");

            migrationBuilder.AddColumn<string>(
                name: "MenuId",
                table: "AspNetRoleClaims",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_MenuId",
                table: "AspNetRoleClaims",
                column: "MenuId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId_MenuId",
                table: "AspNetRoleClaims",
                columns: new[] { "RoleId", "MenuId" });

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetRoleClaims_Menus_MenuId",
                table: "AspNetRoleClaims",
                column: "MenuId",
                principalTable: "Menus",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetRoleClaims_Menus_MenuId",
                table: "AspNetRoleClaims");

            migrationBuilder.DropIndex(
                name: "IX_AspNetRoleClaims_MenuId",
                table: "AspNetRoleClaims");

            migrationBuilder.DropIndex(
                name: "IX_AspNetRoleClaims_RoleId_MenuId",
                table: "AspNetRoleClaims");

            migrationBuilder.DropColumn(
                name: "MenuId",
                table: "AspNetRoleClaims");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");
        }
    }
}
