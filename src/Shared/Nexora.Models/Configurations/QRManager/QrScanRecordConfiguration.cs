using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.QRManager;

namespace Nexora.Models.Configurations.QRManager;

public class QrScanRecordConfiguration : IEntityTypeConfiguration<QrScanRecord>
{
    public void Configure(EntityTypeBuilder<QrScanRecord> builder)
    {
        builder.ToTable("QrScanRecords");
        builder.HasKey(scan => scan.Id);

        builder.Property(scan => scan.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(scan => scan.QrCodeId).HasMaxLength(36).IsUnicode(false);
        builder.HasIndex(scan => new { scan.QrCodeId, scan.ScannedAt });

        builder.HasOne(scan => scan.QrCode)
            .WithMany(principal => principal.ScanRecords)
            .HasForeignKey(scan => scan.QrCodeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}