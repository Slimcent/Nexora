using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Shared;

namespace Nexora.Models.Configurations.Shared;

public class SeedHistoryConfiguration : IEntityTypeConfiguration<SeedHistory>
{
    public void Configure(EntityTypeBuilder<SeedHistory> builder)
    {
        builder.ToTable("SeedHistory", table =>
        {
            table.HasCheckConstraint("CK_SeedHistory_Version", "[Version] > 0");
            table.HasCheckConstraint("CK_SeedHistory_Code", "LEN(LTRIM(RTRIM([Code]))) > 0");
        });
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false)
            .UseCollation("Latin1_General_100_CI_AS");
        builder.Property(entry => entry.CompletedAt).HasColumnType("datetime2")
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        builder.HasIndex(entry => new { entry.Code, entry.Version }).IsUnique();
    }
}