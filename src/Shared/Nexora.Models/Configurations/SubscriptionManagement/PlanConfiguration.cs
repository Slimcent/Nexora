using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("Plans");
        builder.HasKey(plan => plan.Id);

        builder.Property(plan => plan.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(plan => plan.Code).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(plan => plan.Name).HasMaxLength(200).IsUnicode().IsRequired();
        builder.Property(plan => plan.Description).HasMaxLength(1000).IsUnicode();
        builder.HasIndex(plan => plan.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}
