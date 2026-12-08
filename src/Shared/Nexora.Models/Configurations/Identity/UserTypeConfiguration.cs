using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class UserTypeConfiguration : IEntityTypeConfiguration<UserType>
{
    public void Configure(EntityTypeBuilder<UserType> builder)
    {
        builder.ToTable("UserTypes");
        builder.HasKey(type => type.Id);
        builder.Property(type => type.Name).IsRequired().HasMaxLength(50).IsUnicode();
        builder.HasIndex(type => type.Name).IsUnique();

        builder.Property(entry => entry.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false).UseCollation("Latin1_General_100_CI_AS");
        builder.Property(entry => entry.IsSystemDefined).HasDefaultValue(false).IsConcurrencyToken();
        builder.HasIndex(entry => entry.Code).IsUnique();

        TrackerProperties.Configure(builder);
    }
}