using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class GenderConfiguration : IEntityTypeConfiguration<Gender>
{
    public void Configure(EntityTypeBuilder<Gender> builder)
    {
        builder.ToTable("Genders", table =>
            table.HasCheckConstraint("CK_Genders_Code", "LEN(LTRIM(RTRIM([Code]))) > 0"));
        builder.HasKey(gender => gender.Id);
        builder.Property(gender => gender.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false).UseCollation("Latin1_General_100_CI_AS");
        builder.Property(gender => gender.IsSystemDefined).HasDefaultValue(false).IsConcurrencyToken();
        builder.Property(gender => gender.Name).IsRequired().HasMaxLength(50).IsUnicode();
        builder.Property(gender => gender.Description).HasMaxLength(500).IsUnicode();
        builder.HasIndex(gender => gender.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}