using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("Subscriptions", table =>
        {
            table.HasCheckConstraint("CK_Subscriptions_Period", "[EndsAt] IS NULL OR [EndsAt] > [StartsAt]");
        });
        builder.HasKey(subscription => subscription.Id);

        builder.Property(subscription => subscription.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(subscription => subscription.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(subscription => subscription.PlanId).HasMaxLength(36).IsUnicode(false);

        builder.HasIndex(subscription => subscription.OrganisationId).IsUnique()
            .HasFilter("[IsCurrent] = 1");

        builder.HasOne(subscription => subscription.Organisation)
            .WithMany(principal => principal.Subscriptions)
            .HasForeignKey(subscription => subscription.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(subscription => subscription.Plan)
            .WithMany(principal => principal.Subscriptions)
            .HasForeignKey(subscription => subscription.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(subscription => subscription.Status)
            .WithMany(principal => principal.Subscriptions)
            .HasForeignKey(subscription => subscription.SubscriptionStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}