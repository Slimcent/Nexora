using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class SubscriptionChangeConfiguration : IEntityTypeConfiguration<SubscriptionChange>
{
    public void Configure(EntityTypeBuilder<SubscriptionChange> builder)
    {
        builder.ToTable("SubscriptionChanges");
        builder.HasKey(change => change.Id);

        builder.Property(change => change.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(change => change.SubscriptionId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.PreviousPlanId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.NewPlanId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.Reason).HasMaxLength(500).IsUnicode();
        builder.HasIndex(change => new { change.SubscriptionId, change.EffectiveAt });

        builder.HasOne(change => change.Subscription)
            .WithMany()
            .HasForeignKey(change => change.SubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.PreviousPlan)
            .WithMany()
            .HasForeignKey(change => change.PreviousPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.NewPlan)
            .WithMany()
            .HasForeignKey(change => change.NewPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.PreviousStatus)
            .WithMany()
            .HasForeignKey(change => change.PreviousStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.NewStatus)
            .WithMany()
            .HasForeignKey(change => change.NewStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}
