using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Payments;

namespace Nexora.Models.Configurations.Payments;

public class PaymentStatusConfiguration : IEntityTypeConfiguration<PaymentStatus>
{
    public void Configure(EntityTypeBuilder<PaymentStatus> builder)
    {
        builder.ToTable("PaymentStatuses");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.HasIndex(entry => entry.Name).IsUnique();

        builder.HasData(
            new PaymentStatus { Id = 1, Name = "Pending", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new PaymentStatus { Id = 2, Name = "Succeeded", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new PaymentStatus { Id = 3, Name = "Failed", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch });

        TrackerProperties.Configure(builder);
    }
}
