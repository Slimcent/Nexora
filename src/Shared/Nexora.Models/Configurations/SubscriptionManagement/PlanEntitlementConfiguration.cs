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
            table.HasCheckConstraint("CK_PlanEntitlements_MaxStaticQrCodes", "[MaxStaticQrCodes] >= 0");
            table.HasCheckConstraint("CK_PlanEntitlements_MaxDynamicQrCodes", "[MaxDynamicQrCodes] >= 0");
        });
        builder.HasKey(entitlement => entitlement.Id);
        builder.Property(entitlement => entitlement.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.HasIndex(entitlement => entitlement.PlanId).IsUnique();

        builder.Property(entitlement => entitlement.PlanId).HasMaxLength(36).IsUnicode(false);

        builder.HasOne(entitlement => entitlement.Plan)
            .WithOne(principal => principal.Entitlement)
            .HasForeignKey<PlanEntitlement>(entitlement => entitlement.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}