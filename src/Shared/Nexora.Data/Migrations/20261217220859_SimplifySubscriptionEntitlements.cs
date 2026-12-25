using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexora.Data.Migrations
{
    /// <inheritdoc />
    public partial class SimplifySubscriptionEntitlements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>("MaxStaticQrCodes", "PlanEntitlements", type: "bigint", nullable: true);
            migrationBuilder.AddColumn<long>("MaxDynamicQrCodes", "PlanEntitlements", type: "bigint", nullable: true);
            migrationBuilder.AddColumn<bool>("AdvancedAnalyticsEnabled", "PlanEntitlements", type: "bit", nullable: false, defaultValue: false);

            // Execute against the legacy columns at runtime, including in idempotent scripts.
            migrationBuilder.Sql("""
                EXEC(N'
                    SELECT e.[Id], e.[PlanId], e.[Active], e.[Limit], f.[Code],
                           CONVERT(bit, CASE WHEN e.[Active] = 1 AND e.[Enabled] = 1 AND f.[Active] = 1 THEN 1 ELSE 0 END) AS [Available],
                           ROW_NUMBER() OVER (PARTITION BY e.[PlanId] ORDER BY e.[Active] DESC, e.[CreatedAt], e.[Id]) AS [PlanRow]
                    INTO #LegacyEntitlements
                    FROM [PlanEntitlements] e WITH (TABLOCKX, HOLDLOCK)
                    INNER JOIN [Features] f WITH (TABLOCKX, HOLDLOCK) ON f.[Id] = e.[FeatureId];

                    IF EXISTS (
                        SELECT 1 FROM #LegacyEntitlements
                        WHERE [Code] NOT IN (''qr.static.max_count'', ''qr.dynamic.max_count'', ''qr.analytics.advanced'')
                           OR ([Code] = ''qr.analytics.advanced'' AND [Limit] IS NOT NULL)
                           OR ([Available] = 0 AND [Limit] > 0)
                    )
                        THROW 51000, ''Legacy plan entitlements contain values that require an explicit conversion before migration.'', 1;

                    UPDATE e
                       SET [MaxStaticQrCodes] = CASE WHEN s.[Available] = 1 THEN s.[Limit] ELSE 0 END,
                           [MaxDynamicQrCodes] = CASE WHEN d.[Available] = 1 THEN d.[Limit] ELSE 0 END,
                           [AdvancedAnalyticsEnabled] = COALESCE(a.[Available], 0)
                    FROM [PlanEntitlements] e
                    INNER JOIN #LegacyEntitlements keeper ON keeper.[Id] = e.[Id] AND keeper.[PlanRow] = 1
                    LEFT JOIN #LegacyEntitlements s ON s.[PlanId] = keeper.[PlanId] AND s.[Code] = ''qr.static.max_count''
                    LEFT JOIN #LegacyEntitlements d ON d.[PlanId] = keeper.[PlanId] AND d.[Code] = ''qr.dynamic.max_count''
                    LEFT JOIN #LegacyEntitlements a ON a.[PlanId] = keeper.[PlanId] AND a.[Code] = ''qr.analytics.advanced'';

                    DELETE e FROM [PlanEntitlements] e
                    INNER JOIN #LegacyEntitlements legacy ON legacy.[Id] = e.[Id] WHERE legacy.[PlanRow] > 1;
                ');
                """);

            migrationBuilder.DropForeignKey("FK_PlanEntitlements_Features_FeatureId", "PlanEntitlements");
            migrationBuilder.DropIndex("IX_PlanEntitlements_FeatureId", "PlanEntitlements");
            migrationBuilder.DropIndex("IX_PlanEntitlements_PlanId_FeatureId", "PlanEntitlements");
            migrationBuilder.DropCheckConstraint("CK_PlanEntitlements_Limit", "PlanEntitlements");
            migrationBuilder.DropColumn("FeatureId", "PlanEntitlements");
            migrationBuilder.DropColumn("Enabled", "PlanEntitlements");
            migrationBuilder.DropColumn("Limit", "PlanEntitlements");
            migrationBuilder.DropTable("Features");

            migrationBuilder.CreateIndex("IX_PlanEntitlements_PlanId", "PlanEntitlements", "PlanId", unique: true);
            migrationBuilder.AddCheckConstraint("CK_PlanEntitlements_MaxStaticQrCodes", "PlanEntitlements", "[MaxStaticQrCodes] >= 0");
            migrationBuilder.AddCheckConstraint("CK_PlanEntitlements_MaxDynamicQrCodes", "PlanEntitlements", "[MaxDynamicQrCodes] >= 0");

            (string Table, string Column)[] references =
            [
                ("Plans", "NewPlanId"), ("Plans", "PreviousPlanId"),
                ("SubscriptionStatuses", "NewStatusId"), ("SubscriptionStatuses", "PreviousStatusId"),
                ("Subscriptions", "SubscriptionId")
            ];
            foreach ((string table, string column) in references)
            {
                migrationBuilder.DropForeignKey($"FK_SubscriptionChanges_{table}_{column}", "SubscriptionChanges");
            }

            migrationBuilder.DropPrimaryKey("PK_SubscriptionChanges", "SubscriptionChanges");
            migrationBuilder.RenameTable(name: "SubscriptionChanges", newName: "SubscriptionHistories");
            migrationBuilder.AddPrimaryKey("PK_SubscriptionHistories", "SubscriptionHistories", "Id");

            foreach ((string table, string column) in references)
            {
                string index = column == "SubscriptionId" ? "SubscriptionId_EffectiveAt" : column;
                migrationBuilder.RenameIndex(name: $"IX_SubscriptionChanges_{index}", table: "SubscriptionHistories", newName: $"IX_SubscriptionHistories_{index}");
                migrationBuilder.AddForeignKey($"FK_SubscriptionHistories_{table}_{column}", "SubscriptionHistories", column, table, principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException("The legacy entitlement rows cannot be reconstructed exactly. Restore a pre-migration backup to downgrade.");
        }
    }
}
