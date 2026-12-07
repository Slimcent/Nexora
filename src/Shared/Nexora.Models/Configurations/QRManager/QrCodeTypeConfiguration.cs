using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.QRManager;

namespace Nexora.Models.Configurations.QRManager;

public class QrCodeTypeConfiguration : IEntityTypeConfiguration<QrCodeType>
{
    public void Configure(EntityTypeBuilder<QrCodeType> builder)
    {
        builder.ToTable("QrCodeTypes");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Name).HasMaxLength(50).IsUnicode().IsRequired();
        builder.HasIndex(entry => entry.Name).IsUnique();

        builder.HasData(
            new QrCodeType { Id = 1, Name = "Static", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
            new QrCodeType { Id = 2, Name = "Dynamic", CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch });

        TrackerProperties.Configure(builder);
    }
}
