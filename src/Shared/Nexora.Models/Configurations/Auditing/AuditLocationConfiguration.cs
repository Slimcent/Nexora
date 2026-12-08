using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Models.Configurations.Auditing;

public class AuditLocationConfiguration : IEntityTypeConfiguration<AuditLocation>
{
    public void Configure(EntityTypeBuilder<AuditLocation> builder)
    {
        builder.ToTable("AuditLocations");
        builder.HasKey(location => location.Id);

        builder.Property(location => location.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(location => location.AuditTrailId).HasMaxLength(36).IsUnicode(false).IsRequired();
        builder.Property(location => location.IpCountry).HasMaxLength(AppConstants.Location.MaxCountryLength).IsUnicode();
        builder.Property(location => location.IpRegion).HasMaxLength(AppConstants.Location.MaxLocalityLength).IsUnicode();
        builder.Property(location => location.IpCity).HasMaxLength(AppConstants.Location.MaxLocalityLength).IsUnicode();
        builder.Property(location => location.DeviceLocationCapturedAt).HasColumnType("datetime2")
            .HasConversion(value => value, value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null);

        builder.HasIndex(location => location.AuditTrailId).IsUnique();

        builder.HasOne(location => location.AuditTrail)
            .WithOne(audit => audit.Location)
            .HasForeignKey<AuditLocation>(location => location.AuditTrailId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}