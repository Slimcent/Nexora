using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class UserClaimBlacklistConfiguration : IEntityTypeConfiguration<UserClaimBlacklist>
{
    public void Configure(EntityTypeBuilder<UserClaimBlacklist> builder)
    {
        builder.ToTable("UserClaimBlacklist");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(x => x.UserId).HasMaxLength(36).IsUnicode(false).IsRequired();
        builder.Property(x => x.Claim).HasMaxLength(128).IsUnicode(false).IsRequired().UseCollation("Latin1_General_100_CI_AS");
        builder.Property(x => x.MenuId).HasMaxLength(36).IsUnicode(false);

        builder.Property(x => x.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.HasIndex(x => new { x.UserId, x.Claim }).IsUnique().HasFilter("[OrganisationId] IS NULL AND [MenuId] IS NULL");
        builder.HasIndex(x => new { x.OrganisationId, x.UserId, x.Claim }).IsUnique().HasFilter("[OrganisationId] IS NOT NULL AND [MenuId] IS NULL");
        builder.HasIndex(x => new { x.OrganisationId, x.UserId, x.Claim, x.MenuId }).IsUnique().HasFilter("[OrganisationId] IS NOT NULL AND [MenuId] IS NOT NULL");
        builder.HasIndex(x => new { x.UserId, x.Claim, x.MenuId }).IsUnique().HasFilter("[OrganisationId] IS NULL AND [MenuId] IS NOT NULL");

        builder.HasOne(x => x.Organisation)
            .WithMany()
            .HasForeignKey(x => x.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Menu).WithMany().HasForeignKey(x => x.MenuId).OnDelete(DeleteBehavior.Restrict);
        TrackerProperties.Configure(builder);
    }
}