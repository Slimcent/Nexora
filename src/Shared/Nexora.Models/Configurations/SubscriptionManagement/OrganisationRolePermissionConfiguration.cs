using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class OrganisationRolePermissionConfiguration : IEntityTypeConfiguration<OrganisationRolePermission>
{
    public void Configure(EntityTypeBuilder<OrganisationRolePermission> builder)
    {
        builder.ToTable("OrganisationRolePermissions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.HasIndex(x => new { x.OrganisationId, x.RoleId, x.PermissionId }).IsUnique();
        builder.Property(x => x.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(x => x.RoleId).HasMaxLength(36).IsUnicode(false);
        builder.Property(x => x.PermissionId).HasMaxLength(36).IsUnicode(false);
        builder.HasOne(x => x.Organisation).WithMany().HasForeignKey(x => x.OrganisationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Restrict);
        TrackerProperties.Configure(builder);
    }
}