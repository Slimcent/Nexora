using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationUserClaimConfiguration : IEntityTypeConfiguration<ApplicationUserClaim>
{
    public void Configure(EntityTypeBuilder<ApplicationUserClaim> builder)
    {
        builder.ToTable("AspNetUserClaims");
        builder.HasKey(claim => claim.Id);

        builder.Property(claim => claim.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(claim => claim.OrganisationMembershipId).HasMaxLength(36).IsUnicode(false);
        builder.Property(claim => claim.MenuId).HasMaxLength(36).IsUnicode(false);
        builder.Property(claim => claim.ClaimType).IsRequired().HasMaxLength(256).IsUnicode();
        builder.Property(claim => claim.ClaimValue).IsRequired().HasMaxLength(256).IsUnicode();

        builder.HasIndex(claim => new
        {
            claim.UserId,
            claim.OrganisationMembershipId,
            claim.MenuId,
            claim.ClaimType,
            claim.ClaimValue
        })
        .IsUnique()
        .HasFilter(null);

        builder.HasOne(claim => claim.User)
            .WithMany(user => user.Claims)
            .HasForeignKey(claim => claim.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(claim => claim.Menu)
            .WithMany()
            .HasForeignKey(claim => claim.MenuId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(claim => claim.OrganisationMembership)
            .WithMany(membership => membership.UserClaims)
            .HasForeignKey(claim => new
            {
                claim.OrganisationMembershipId,
                claim.UserId
            })
            .HasPrincipalKey(membership => new
            {
                membership.Id,
                membership.UserId
            })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}
