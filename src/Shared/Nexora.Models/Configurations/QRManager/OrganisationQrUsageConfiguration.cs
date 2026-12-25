
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.QRManager;

namespace Nexora.Models.Configurations.QRManager;

public class OrganisationQrUsageConfiguration : IEntityTypeConfiguration<OrganisationQrUsage>
{
    public void Configure(EntityTypeBuilder<OrganisationQrUsage> builder)
    {
        builder.ToTable("OrganisationQrUsages", table =>
        {
            table.HasCheckConstraint(
                "CK_OrganisationQrUsages_StaticCount",
                "[StaticCount] >= 0");

            table.HasCheckConstraint(
                "CK_OrganisationQrUsages_DynamicCount",
                "[DynamicCount] >= 0");
        });

        builder.HasKey(usage => usage.Id);

        builder.Property(usage => usage.Id)
            .IsRequired()
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(usage => usage.OrganisationId)
            .IsRequired()
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.HasIndex(usage => usage.OrganisationId)
            .IsUnique();

        builder.HasOne(usage => usage.Organisation)
            .WithOne(principal => principal.QrUsage)
            .HasForeignKey<OrganisationQrUsage>(
                usage => usage.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(usage => usage.StaticCount)
            .IsRequired()
            .HasDefaultValue(0);

        builder.Property(usage => usage.DynamicCount)
            .IsRequired()
            .HasDefaultValue(0);

        builder.Property(usage => usage.Active)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(usage => usage.CreatedBy)
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(usage => usage.UpdatedBy)
            .HasMaxLength(36)
            .IsUnicode(false);

        builder.Property(usage => usage.CreatedAt)
            .IsRequired();

        builder.Property(usage => usage.UpdatedAt)
            .IsRequired();
    }
}