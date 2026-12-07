using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class FeatureConfiguration : IEntityTypeConfiguration<Feature>
{
    public void Configure(EntityTypeBuilder<Feature> builder)
    {
        builder.ToTable("Features");
        builder.HasKey(feature => feature.Id);

        builder.Property(feature => feature.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(feature => feature.Code).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(feature => feature.Name).HasMaxLength(200).IsUnicode().IsRequired();
        builder.Property(feature => feature.Description).HasMaxLength(1000).IsUnicode();
        builder.HasIndex(feature => feature.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}
