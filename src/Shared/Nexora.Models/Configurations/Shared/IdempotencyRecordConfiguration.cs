using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Shared;

namespace Nexora.Models.Configurations.Shared;

public class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords", table =>
        {
            table.HasCheckConstraint("CK_IdempotencyRecords_Expiry", "[ExpiresAt] > [CreatedAt]");
            table.HasCheckConstraint("CK_IdempotencyRecords_Completion", "([CompletedAt] IS NULL AND [ResponseStatusCode] IS NULL AND [ResourceId] IS NULL) OR ([CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [ResponseStatusCode] IS NOT NULL AND [ResponseStatusCode] BETWEEN 100 AND 599)");
        });
        builder.HasKey(record => record.Id);

        builder.Property(record => record.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(record => record.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(record => record.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(record => record.Operation).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(record => record.Key).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(record => record.Key).UseCollation("Latin1_General_100_BIN2");
        builder.Property(record => record.RequestHash).HasColumnType("binary(32)");
        builder.Property(record => record.ResourceId).HasMaxLength(36).IsUnicode(false);

        builder.HasIndex(record => new { record.OrganisationId, record.UserId, record.Operation, record.Key }).IsUnique();
        builder.HasIndex(record => record.ExpiresAt);

        builder.HasOne(record => record.Organisation)
            .WithMany(principal => principal.IdempotencyRecords)
            .HasForeignKey(record => record.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(record => record.User)
            .WithMany()
            .HasForeignKey(record => record.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}