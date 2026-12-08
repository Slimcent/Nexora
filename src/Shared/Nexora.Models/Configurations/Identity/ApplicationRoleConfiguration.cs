using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.ToTable("AspNetRoles", table =>
            table.HasCheckConstraint("CK_AspNetRoles_Code", "LEN(LTRIM(RTRIM([Code]))) > 0"));
        builder.HasKey(role => role.Id);
        builder.Property(role => role.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(role => role.Name).HasMaxLength(256).IsUnicode();
        builder.Property(role => role.Code).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false).UseCollation("Latin1_General_100_CI_AS");
        builder.Property(role => role.IsSystemDefined).HasDefaultValue(false).IsConcurrencyToken();
        builder.HasIndex(role => role.Code).IsUnique();
        builder.Property(role => role.NormalizedName).HasMaxLength(256).IsUnicode();
        builder.Property(role => role.Description).IsRequired().HasMaxLength(500).IsUnicode();
        builder.Property(role => role.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasIndex(role => role.NormalizedName).HasDatabaseName("RoleNameIndex").IsUnique();

        builder.HasOne(role => role.RoleType)
            .WithMany()
            .HasForeignKey(role => role.RoleTypeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}