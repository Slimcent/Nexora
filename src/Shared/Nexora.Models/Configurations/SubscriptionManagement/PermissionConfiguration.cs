using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions");
        builder.HasKey(permission => permission.Id);

        builder.Property(permission => permission.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(permission => permission.ClaimValue).IsRequired().HasMaxLength(128).IsUnicode(false);
        builder.Property(permission => permission.Name).IsRequired().HasMaxLength(200).IsUnicode();
        builder.Property(permission => permission.Description).HasMaxLength(1000).IsUnicode();

        builder.HasIndex(permission => permission.ClaimValue).IsUnique();

        builder.HasOne(permission => permission.RoleType)
            .WithMany()
            .HasForeignKey(permission => permission.RoleTypeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}