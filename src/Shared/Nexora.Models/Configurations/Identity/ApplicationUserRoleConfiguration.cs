using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationUserRoleConfiguration : IEntityTypeConfiguration<ApplicationUserRole>
{
    public void Configure(EntityTypeBuilder<ApplicationUserRole> builder)
    {
        builder.ToTable("AspNetUserRoles");
        builder.HasKey(assignment => assignment.Id);

        builder.Property(assignment => assignment.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(assignment => assignment.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(assignment => assignment.RoleId).HasMaxLength(36).IsUnicode(false);
        builder.Property(assignment => assignment.OrganisationMembershipId).HasMaxLength(36).IsUnicode(false);

        builder.HasIndex(assignment => assignment.UserId)
            .IsUnique()
            .HasFilter("[OrganisationMembershipId] IS NULL");

        builder.HasIndex(assignment => assignment.OrganisationMembershipId)
            .IsUnique()
            .HasFilter("[OrganisationMembershipId] IS NOT NULL");

        builder.HasOne(assignment => assignment.User)
            .WithMany(user => user.UserRoles)
            .HasForeignKey(assignment => assignment.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(assignment => assignment.Role)
            .WithMany(role => role.UserRoles)
            .HasForeignKey(assignment => assignment.RoleId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(assignment => assignment.OrganisationMembership)
            .WithMany()
            .HasForeignKey(assignment => new { assignment.OrganisationMembershipId, assignment.UserId })
            .HasPrincipalKey(membership => new { membership.Id, membership.UserId })
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}