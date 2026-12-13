using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class PlanEntitlementConfiguration : IEntityTypeConfiguration<PlanEntitlement>
{
    public void Configure(EntityTypeBuilder<PlanEntitlement> builder)
    {
        builder.ToTable("PlanEntitlements", table =>
        {
            table.HasCheckConstraint("CK_PlanEntitlements_Limit", "[Limit] IS NULL OR [Limit] >= 0");
        });
        builder.HasKey(entitlement => entitlement.Id);
        builder.Property(entitlement => entitlement.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.HasIndex(entitlement => new { entitlement.PlanId, entitlement.FeatureId }).IsUnique();

        builder.Property(entitlement => entitlement.PlanId).HasMaxLength(36).IsUnicode(false);
        builder.Property(entitlement => entitlement.FeatureId).HasMaxLength(36).IsUnicode(false);

        builder.HasOne(entitlement => entitlement.Plan)
            .WithMany()
            .HasForeignKey(entitlement => entitlement.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(entitlement => entitlement.Feature)
            .WithMany()
            .HasForeignKey(entitlement => entitlement.FeatureId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}