using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    public void Configure(EntityTypeBuilder<Organisation> builder)
    {
        builder.ToTable("Organisations");
        builder.HasKey(organisation => organisation.Id);

        builder.Property(organisation => organisation.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(organisation => organisation.Name).IsRequired().HasMaxLength(200).IsUnicode();
        builder.Property(organisation => organisation.Description).HasMaxLength(1000).IsUnicode();

        TrackerProperties.Configure(builder);
    }
}
