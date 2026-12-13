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
        builder.Property(claim => claim.ClaimType).IsRequired().HasMaxLength(256).IsUnicode();
        builder.Property(claim => claim.ClaimValue).IsRequired().HasMaxLength(2048).IsUnicode();

        builder.HasOne(claim => claim.User)
            .WithMany(user => user.Claims)
            .HasForeignKey(claim => claim.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.MenuId).HasMaxLength(36).IsUnicode(false);
        builder.HasIndex(x => new { x.UserId, x.MenuId });
        builder.HasOne(x => x.Menu)
            .WithMany()
            .HasForeignKey(x => x.MenuId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}