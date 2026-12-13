
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Menus;

namespace Nexora.Models.Configurations.Menus;

public class MenuClaimConfiguration : IEntityTypeConfiguration<MenuClaim>
{
    public void Configure(EntityTypeBuilder<MenuClaim> builder)
    {
        builder.ToTable("MenuClaims");

        builder.HasKey(menuClaim => menuClaim.Id);

        builder.Property(menuClaim => menuClaim.Id)
            .IsRequired()
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(menuClaim => menuClaim.MenuId)
            .IsRequired()
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(menuClaim => menuClaim.ClaimValue)
            .IsRequired()
            .HasMaxLength(128)
            .IsUnicode(false);

        builder.HasIndex(menuClaim => new
        {
            menuClaim.MenuId,
            menuClaim.RoleTypeId,
            menuClaim.ClaimValue
        }).IsUnique();

        builder.HasOne(menuClaim => menuClaim.Menu)
            .WithMany(menu => menu.MenuClaims)
            .HasForeignKey(menuClaim => menuClaim.MenuId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(menuClaim => menuClaim.RoleType)
            .WithMany()
            .HasForeignKey(menuClaim => menuClaim.RoleTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(menuClaim => menuClaim.Active)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(menuClaim => menuClaim.CreatedBy)
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(menuClaim => menuClaim.UpdatedBy)
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(menuClaim => menuClaim.CreatedAt)
            .IsRequired();

        builder.Property(menuClaim => menuClaim.UpdatedAt)
            .IsRequired();
    }
}