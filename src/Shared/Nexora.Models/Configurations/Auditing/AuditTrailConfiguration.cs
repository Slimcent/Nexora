using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Models.Configurations.Auditing;

public class AuditTrailConfiguration : IEntityTypeConfiguration<AuditTrail>
{
    public void Configure(EntityTypeBuilder<AuditTrail> builder)
    {
        builder.ToTable("AuditTrails");
        builder.HasKey(audit => audit.Id);

        builder.Property(audit => audit.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(audit => audit.ActorUserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(audit => audit.ActorUsername).HasMaxLength(256).IsUnicode();
        builder.Property(audit => audit.EndpointName).HasMaxLength(200).IsUnicode();
        builder.Property(audit => audit.EventName).HasMaxLength(200).IsUnicode();
        builder.Property(audit => audit.HttpMethod).HasMaxLength(10).IsUnicode(false);
        builder.Property(audit => audit.EntityType).HasMaxLength(100).IsUnicode();
        builder.Property(audit => audit.EntityId).HasMaxLength(450).IsUnicode();
        builder.Property(audit => audit.Description).HasMaxLength(1000).IsUnicode();
        builder.Property(audit => audit.OldValues).HasColumnType("nvarchar(max)");
        builder.Property(audit => audit.NewValues).HasColumnType("nvarchar(max)");
        builder.Property(audit => audit.IpAddress).HasMaxLength(45).IsUnicode(false);
        builder.Property(audit => audit.UserAgent).HasMaxLength(512).IsUnicode();
        builder.Property(audit => audit.CorrelationId).HasMaxLength(100).IsUnicode();
        builder.Property(audit => audit.CreatedAt).HasColumnType("datetime2").IsRequired()
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        builder.HasIndex(audit => audit.ActorUserId);
        builder.HasIndex(audit => new { audit.EntityType, audit.EntityId });
        builder.HasIndex(audit => audit.CreatedAt);
        builder.HasIndex(audit => audit.CorrelationId);

        builder.HasOne(audit => audit.Outcome)
            .WithMany(outcome => outcome.AuditTrails)
            .HasForeignKey(audit => audit.OutcomeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
