using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationUserRoleConfiguration : IEntityTypeConfiguration<ApplicationUserRole>
{
    public void Configure(EntityTypeBuilder<ApplicationUserRole> builder)
    {
        builder.ToTable("AspNetUserRoles");
        builder.HasKey(assignment => new { assignment.UserId, assignment.RoleId });
        builder.Property(assignment => assignment.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(assignment => assignment.RoleId).HasMaxLength(36).IsUnicode(false);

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

        TrackerProperties.Configure(builder);
    }
}
