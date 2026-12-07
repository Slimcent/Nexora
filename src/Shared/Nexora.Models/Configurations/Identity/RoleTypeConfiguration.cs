using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class RoleTypeConfiguration : IEntityTypeConfiguration<RoleType>
{
    public void Configure(EntityTypeBuilder<RoleType> builder)
    {
        builder.ToTable("RoleTypes");
        builder.HasKey(type => type.Id);
        builder.Property(type => type.Name).IsRequired().HasMaxLength(50).IsUnicode();
        builder.HasIndex(type => type.Name).IsUnique();

        builder.HasData(
            new RoleType { Id = 1, Name = "Platform", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new RoleType { Id = 2, Name = "Organisation", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch });

        TrackerProperties.Configure(builder);
    }
}
