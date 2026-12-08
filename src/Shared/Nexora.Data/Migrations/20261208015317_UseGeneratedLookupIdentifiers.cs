using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseGeneratedLookupIdentifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QrCodes_QrCodeTypes_QrCodeTypeId",
                table: "QrCodes");

            migrationBuilder.DropIndex(
                name: "IX_QrCodes_QrCodeTypeId",
                table: "QrCodes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QrCodes_PublicCode",
                table: "QrCodes");

            // Existing reference records remain in place when model-managed seeding is retired.
            migrationBuilder.AddColumn<string>(
                name: "QrCodeTypeCode",
                table: "QrCodes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.Sql("""
                UPDATE qr SET [QrCodeTypeCode] = type.[Code]
                FROM [QrCodes] AS qr
                INNER JOIN [QrCodeTypes] AS type ON type.[Id] = qr.[QrCodeTypeId];
                """);

            migrationBuilder.AlterColumn<string>(
                name: "QrCodeTypeCode",
                table: "QrCodes",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: false,
                collation: "Latin1_General_100_CI_AS",
                oldClrType: typeof(string),
                oldType: "varchar(64)",
                oldUnicode: false,
                oldMaxLength: 64,
                oldNullable: true,
                oldCollation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_QrCodeTypes_Id_Code",
                table: "QrCodeTypes",
                columns: new[] { "Id", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_QrCodes_QrCodeTypeId_QrCodeTypeCode",
                table: "QrCodes",
                columns: new[] { "QrCodeTypeId", "QrCodeTypeCode" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_QrCodes_PublicCode",
                table: "QrCodes",
                sql: "([QrCodeTypeCode] = 'STATIC' AND [PublicCode] IS NULL) OR ([QrCodeTypeCode] = 'DYNAMIC' AND [PublicCode] IS NOT NULL AND LEN([PublicCode]) > 0)");

            migrationBuilder.AddForeignKey(
                name: "FK_QrCodes_QrCodeTypes_QrCodeTypeId_QrCodeTypeCode",
                table: "QrCodes",
                columns: new[] { "QrCodeTypeId", "QrCodeTypeCode" },
                principalTable: "QrCodeTypes",
                principalColumns: new[] { "Id", "Code" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QrCodes_QrCodeTypes_QrCodeTypeId_QrCodeTypeCode",
                table: "QrCodes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_QrCodeTypes_Id_Code",
                table: "QrCodeTypes");

            migrationBuilder.DropIndex(
                name: "IX_QrCodes_QrCodeTypeId_QrCodeTypeCode",
                table: "QrCodes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QrCodes_PublicCode",
                table: "QrCodes");

            migrationBuilder.DropColumn(
                name: "QrCodeTypeCode",
                table: "QrCodes");

            migrationBuilder.CreateIndex(
                name: "IX_QrCodes_QrCodeTypeId",
                table: "QrCodes",
                column: "QrCodeTypeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QrCodes_PublicCode",
                table: "QrCodes",
                sql: "([QrCodeTypeId] = 1 AND [PublicCode] IS NULL) OR ([QrCodeTypeId] = 2 AND [PublicCode] IS NOT NULL AND LEN([PublicCode]) > 0)");

            migrationBuilder.AddForeignKey(
                name: "FK_QrCodes_QrCodeTypes_QrCodeTypeId",
                table: "QrCodes",
                column: "QrCodeTypeId",
                principalTable: "QrCodeTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
