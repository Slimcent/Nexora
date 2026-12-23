using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class UserClaimBlacklistConfiguration : IEntityTypeConfiguration<UserClaimBlacklist>
{
    public void Configure(EntityTypeBuilder<UserClaimBlacklist> builder)
    {
        builder.ToTable("UserClaimBlacklist", table =>
        {
            table.HasCheckConstraint(
                "CK_UserClaimBlacklist_ValidScope",
                """
                (
                    ([UserId] IS NOT NULL AND [RoleId] IS NULL)
                    OR
                    ([UserId] IS NULL AND [OrganisationId] IS NOT NULL)
                )
                """);
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(x => x.UserId).HasMaxLength(36).IsUnicode(false).IsRequired(false);
        builder.Property(x => x.Claim).HasMaxLength(256).IsUnicode().IsRequired().UseCollation("Latin1_General_100_CI_AS");
        builder.Property(x => x.MenuId).HasMaxLength(36).IsUnicode(false);
        builder.Property(x => x.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(x => x.RoleId).HasMaxLength(36).IsUnicode(false);

        builder.HasIndex(x => new
        {
            x.UserId,
            x.OrganisationId,
            x.RoleId,
            x.Claim
        })
        .IsUnique()
        .HasFilter(null);

        builder.HasOne(x => x.Organisation)
            .WithMany(principal => principal.ClaimBlacklist)
            .HasForeignKey(x => x.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Role)
            .WithMany()
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Menu)
            .WithMany()
            .HasForeignKey(x => x.MenuId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}