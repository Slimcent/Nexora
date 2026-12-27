using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class OrganisationInvitationConfiguration : IEntityTypeConfiguration<OrganisationInvitation>
{
    public void Configure(EntityTypeBuilder<OrganisationInvitation> builder)
    {
        builder.ToTable("OrganisationInvitations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(x => x.OrganisationId).HasMaxLength(36).IsUnicode(false).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(256).IsRequired();
        builder.Property(x => x.RoleId).HasMaxLength(36).IsUnicode(false).IsRequired();
        builder.Property(x => x.InvitationStatusId).IsRequired();
        builder.Property(x => x.TokenHash).HasColumnType("binary(32)").IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();

        builder.HasIndex(x => new { x.OrganisationId, x.Email });
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => x.ExpiresAt);

        builder.HasOne(x => x.Organisation).WithMany(principal => principal.Invitations).HasForeignKey(x => x.OrganisationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Role).WithMany(principal => principal.OrganisationInvitations).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.InvitationStatus).WithMany(principal => principal.Invitations).HasForeignKey(x => x.InvitationStatusId).OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}