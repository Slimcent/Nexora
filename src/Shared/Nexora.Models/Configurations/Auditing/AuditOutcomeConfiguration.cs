using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Models.Configurations.Auditing;

public class AuditOutcomeConfiguration : IEntityTypeConfiguration<AuditOutcome>
{
    public void Configure(EntityTypeBuilder<AuditOutcome> builder)
    {
        builder.ToTable("AuditOutcomes");
        builder.HasKey(outcome => outcome.Id);

        builder.Property(outcome => outcome.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.Property(outcome => outcome.Description).HasMaxLength(500).IsUnicode();

        builder.HasIndex(outcome => outcome.Name).IsUnique();

        builder.Property(entry => entry.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false).UseCollation("Latin1_General_100_CI_AS");
        builder.Property(entry => entry.IsSystemDefined).HasDefaultValue(false).IsConcurrencyToken();
        builder.HasIndex(entry => entry.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}