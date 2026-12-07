using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Payments;

namespace Nexora.Models.Configurations.Payments;

public class InvoiceStatusConfiguration : IEntityTypeConfiguration<InvoiceStatus>
{
    public void Configure(EntityTypeBuilder<InvoiceStatus> builder)
    {
        builder.ToTable("InvoiceStatuses");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.HasIndex(entry => entry.Name).IsUnique();

        builder.HasData(
            new InvoiceStatus { Id = 1, Name = "Open", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new InvoiceStatus { Id = 2, Name = "Paid", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new InvoiceStatus { Id = 3, Name = "Void", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch });

        TrackerProperties.Configure(builder);
    }
}
