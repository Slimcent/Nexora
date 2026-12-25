using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class OrganisationMembershipConfiguration : IEntityTypeConfiguration<OrganisationMembership>
{
    public void Configure(EntityTypeBuilder<OrganisationMembership> builder)
    {
        builder.ToTable("OrganisationMemberships");
        builder.HasKey(membership => membership.Id);

        builder.HasAlternateKey(membership => new
        {
            membership.Id,
            membership.UserId
        });

        builder.Property(membership => membership.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(membership => membership.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(membership => membership.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(membership => membership.Active).IsConcurrencyToken();

        builder.Property(membership => membership.IsCurrent)
            .IsRequired()
            .HasDefaultValue(false);

        builder.HasIndex(membership => membership.UserId);

        builder.HasIndex(membership => membership.UserId, "IX_OrganisationMembership_CurrentUser")
            .IsUnique()
            .HasDatabaseName("IX_OrganisationMembership_CurrentUser")
            .HasFilter("[IsCurrent] = 1");

        builder.HasIndex(membership => new { membership.OrganisationId, membership.UserId })
            .IsUnique()
            .HasFilter("[Active] = 1");

        builder.HasOne(membership => membership.Organisation)
            .WithMany(organisation => organisation.Memberships)
            .HasForeignKey(membership => membership.OrganisationId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(membership => membership.User)
            .WithMany(principal => principal.OrganisationMemberships)
            .HasForeignKey(membership => membership.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}