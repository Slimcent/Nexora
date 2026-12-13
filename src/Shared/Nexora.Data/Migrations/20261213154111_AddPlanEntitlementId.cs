using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanEntitlementId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.AddColumn<string>(
                name: "Id",
                table: "PlanEntitlements",
                type: "varchar(36)",
                unicode: false,
                maxLength: 36,
                nullable: true);

            migrationBuilder.Sql(
                "EXEC(N'UPDATE [PlanEntitlements] SET [Id] = CONVERT(varchar(36), NEWID()) WHERE [Id] IS NULL;')");

            migrationBuilder.AlterColumn<string>(
                name: "Id",
                table: "PlanEntitlements",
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
                name: "PK_PlanEntitlements",
                table: "PlanEntitlements");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlanEntitlements",
                table: "PlanEntitlements",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_PlanEntitlements_PlanId_FeatureId",
                table: "PlanEntitlements",
                columns: new[] { "PlanId", "FeatureId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_PlanEntitlements",
                table: "PlanEntitlements");

            migrationBuilder.DropIndex(
                name: "IX_PlanEntitlements_PlanId_FeatureId",
                table: "PlanEntitlements");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "PlanEntitlements");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlanEntitlements",
                table: "PlanEntitlements",
                columns: new[] { "PlanId", "FeatureId" });
        }
    }
}
