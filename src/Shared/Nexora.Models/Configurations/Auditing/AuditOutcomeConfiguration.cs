using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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

        builder.HasData(
            new AuditOutcome { Id = 1, Name = "Success", Description = "The operation completed successfully." },
            new AuditOutcome { Id = 2, Name = "Failed", Description = "The operation failed." },
            new AuditOutcome { Id = 3, Name = "Denied", Description = "The operation was rejected or not permitted." });
    }
}
