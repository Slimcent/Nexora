using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Configurations.SubscriptionManagement;

public class SubscriptionStatusConfiguration : IEntityTypeConfiguration<SubscriptionStatus>
{
    public void Configure(EntityTypeBuilder<SubscriptionStatus> builder)
    {
        builder.ToTable("SubscriptionStatuses");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.HasIndex(entry => entry.Name).IsUnique();

        builder.HasData(
            new SubscriptionStatus { Id = 1, Name = "Trial", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new SubscriptionStatus { Id = 2, Name = "Active", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new SubscriptionStatus { Id = 3, Name = "PastDue", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new SubscriptionStatus { Id = 4, Name = "Cancelled", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new SubscriptionStatus { Id = 5, Name = "Expired", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch });

        TrackerProperties.Configure(builder);
    }
}
