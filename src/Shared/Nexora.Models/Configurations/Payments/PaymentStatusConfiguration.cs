using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Payments;

namespace Nexora.Models.Configurations.Payments;

public class PaymentStatusConfiguration : IEntityTypeConfiguration<PaymentStatus>
{
    public void Configure(EntityTypeBuilder<PaymentStatus> builder)
    {
        builder.ToTable("PaymentStatuses");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.HasIndex(entry => entry.Name).IsUnique();

        builder.Property(entry => entry.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false).UseCollation("Latin1_General_100_CI_AS");
        builder.Property(entry => entry.IsSystemDefined).HasDefaultValue(false).IsConcurrencyToken();
        builder.HasIndex(entry => entry.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}