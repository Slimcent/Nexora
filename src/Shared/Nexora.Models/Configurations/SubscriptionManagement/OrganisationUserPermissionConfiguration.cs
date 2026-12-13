using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class OrganisationUserPermissionConfiguration : IEntityTypeConfiguration<OrganisationUserPermission>
{
    public void Configure(EntityTypeBuilder<OrganisationUserPermission> builder)
    {
        builder.ToTable("OrganisationUserPermissions");
        builder.HasKey(grant => grant.Id);
        builder.Property(grant => grant.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.HasIndex(grant => new { grant.OrganisationMembershipId, grant.PermissionId }).IsUnique();

        builder.Property(grant => grant.OrganisationMembershipId).HasMaxLength(36).IsUnicode(false);
        builder.Property(grant => grant.PermissionId).HasMaxLength(36).IsUnicode(false);

        builder.HasOne(grant => grant.OrganisationMembership)
            .WithMany(membership => membership.UserPermissions)
            .HasForeignKey(grant => grant.OrganisationMembershipId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(grant => grant.Permission)
            .WithMany()
            .HasForeignKey(grant => grant.PermissionId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}