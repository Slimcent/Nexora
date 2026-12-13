using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScopeUserClaimsToMenus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims");

            migrationBuilder.AddColumn<string>(
                name: "MenuId",
                table: "AspNetUserClaims",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_MenuId",
                table: "AspNetUserClaims",
                column: "MenuId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId_MenuId",
                table: "AspNetUserClaims",
                columns: new[] { "UserId", "MenuId" });

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUserClaims_Menus_MenuId",
                table: "AspNetUserClaims",
                column: "MenuId",
                principalTable: "Menus",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUserClaims_Menus_MenuId",
                table: "AspNetUserClaims");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUserClaims_MenuId",
                table: "AspNetUserClaims");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUserClaims_UserId_MenuId",
                table: "AspNetUserClaims");

            migrationBuilder.DropColumn(
                name: "MenuId",
                table: "AspNetUserClaims");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");
        }
    }
}
