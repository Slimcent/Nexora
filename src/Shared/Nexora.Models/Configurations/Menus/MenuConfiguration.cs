using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Menus;

namespace Nexora.Models.Configurations.Menus;

public class MenuConfiguration : IEntityTypeConfiguration<Menu>
{
    public void Configure(EntityTypeBuilder<Menu> builder)
    {
        builder.ToTable("Menus", table =>
            table.HasCheckConstraint("CK_Menus_ParentMenuId", "[ParentMenuId] IS NULL OR [ParentMenuId] <> [Id]"));
        builder.HasKey(menu => menu.Id);

        builder.Property(menu => menu.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(menu => menu.Name).IsRequired().HasMaxLength(200).IsUnicode();
        builder.Property(menu => menu.Url).HasMaxLength(2048).IsUnicode();
        builder.Property(menu => menu.Icon).HasMaxLength(100).IsUnicode();
        builder.Property(menu => menu.ParentMenuId).HasMaxLength(36).IsUnicode(false);

        builder.HasIndex(menu => new { menu.RoleTypeId, menu.ParentMenuId, menu.OrderId });

        builder.HasOne(menu => menu.RoleType)
            .WithMany()
            .HasForeignKey(menu => menu.RoleTypeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(menu => menu.ParentMenu)
            .WithMany(parent => parent.SubMenus)
            .HasForeignKey(menu => menu.ParentMenuId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}
