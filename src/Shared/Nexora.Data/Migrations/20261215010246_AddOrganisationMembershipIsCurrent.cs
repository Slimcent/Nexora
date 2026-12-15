using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrganisationMembershipIsCurrent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "OrganisationMemberships",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_OrganisationMembership_CurrentUser",
                table: "OrganisationMemberships",
                column: "UserId",
                unique: true,
                filter: "[IsCurrent] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrganisationMembership_CurrentUser",
                table: "OrganisationMemberships");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "OrganisationMemberships");
        }
    }
}
