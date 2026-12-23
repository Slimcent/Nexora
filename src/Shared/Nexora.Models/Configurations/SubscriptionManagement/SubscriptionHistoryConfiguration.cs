using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class SubscriptionHistoryConfiguration : IEntityTypeConfiguration<SubscriptionHistory>
{
    public void Configure(EntityTypeBuilder<SubscriptionHistory> builder)
    {
        builder.ToTable("SubscriptionHistories");
        builder.HasKey(change => change.Id);

        builder.Property(change => change.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(change => change.SubscriptionId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.PreviousPlanId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.NewPlanId).HasMaxLength(36).IsUnicode(false);
        builder.Property(change => change.Reason).HasMaxLength(500).IsUnicode();
        builder.HasIndex(change => new { change.SubscriptionId, change.EffectiveAt });

        builder.HasOne(change => change.Subscription)
            .WithMany(principal => principal.Histories)
            .HasForeignKey(change => change.SubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.PreviousPlan)
            .WithMany(principal => principal.HistoriesFromPlan)
            .HasForeignKey(change => change.PreviousPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.NewPlan)
            .WithMany(principal => principal.HistoriesToPlan)
            .HasForeignKey(change => change.NewPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.PreviousStatus)
            .WithMany(principal => principal.HistoriesFromStatus)
            .HasForeignKey(change => change.PreviousStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(change => change.NewStatus)
            .WithMany(principal => principal.HistoriesToStatus)
            .HasForeignKey(change => change.NewStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}