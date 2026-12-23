using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationRoleClaimConfiguration : IEntityTypeConfiguration<ApplicationRoleClaim>
{
    public void Configure(EntityTypeBuilder<ApplicationRoleClaim> builder)
    {
        builder.ToTable("AspNetRoleClaims");
        builder.HasKey(claim => claim.Id);

        builder.Property(claim => claim.RoleId).HasMaxLength(36).IsUnicode(false);
        builder.Property(claim => claim.MenuId).HasMaxLength(36).IsUnicode(false);
        builder.Property(claim => claim.ClaimType).IsRequired().HasMaxLength(256).IsUnicode();
        builder.Property(claim => claim.ClaimValue).IsRequired().HasMaxLength(256).IsUnicode();

        builder.HasIndex(claim => new
        {
            claim.RoleId,
            claim.MenuId,
            claim.ClaimType,
            claim.ClaimValue
        })
        .IsUnique()
        .HasFilter(null);

        builder.HasOne(claim => claim.Role)
            .WithMany(role => role.RoleClaims)
            .HasForeignKey(claim => claim.RoleId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(claim => claim.Menu)
            .WithMany()
            .HasForeignKey(claim => claim.MenuId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}