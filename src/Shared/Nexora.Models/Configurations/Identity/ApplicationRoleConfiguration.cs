using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.ToTable("AspNetRoles");
        builder.HasKey(role => role.Id);
        builder.Property(role => role.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(role => role.Name).HasMaxLength(256).IsUnicode();
        builder.Property(role => role.NormalizedName).HasMaxLength(256).IsUnicode();
        builder.Property(role => role.Description).IsRequired().HasMaxLength(500).IsUnicode();
        builder.Property(role => role.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasIndex(role => role.NormalizedName).HasDatabaseName("RoleNameIndex").IsUnique();

        builder.HasOne(role => role.RoleType)
            .WithMany()
            .HasForeignKey(role => role.RoleTypeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(
            CreateRole("af7500f2-3af3-4ea6-9c6f-032399103169", "SuperAdmin", "Platform administrator", 1),
            CreateRole("03fb7062-b309-4930-ae26-1cfbe63de318", "Support", "Platform support", 1),
            CreateRole("a82e82c1-8cfe-4182-a682-8b05ed385acc", "Owner", "Organisation owner", 2),
            CreateRole("6151286d-153c-4118-bc8e-21980287e0cb", "Admin", "Organisation administrator", 2),
            CreateRole("e1e73220-dad2-4c0a-bf03-cd40f98054b7", "Member", "Organisation member", 2));

        TrackerProperties.Configure(builder);
    }

    private static ApplicationRole CreateRole(string id, string name, string description, long roleTypeId)
    {
        return new ApplicationRole
        {
            Id = id,
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            Description = description,
            RoleTypeId = roleTypeId,
            ConcurrencyStamp = id,
            CreatedAt = DateTime.UnixEpoch,
            UpdatedAt = DateTime.UnixEpoch
        };
    }
}
