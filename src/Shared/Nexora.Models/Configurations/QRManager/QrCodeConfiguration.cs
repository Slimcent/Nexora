using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Constants;
using Nexora.Models.Entities.QRManager;

namespace Nexora.Models.Configurations.QRManager;

public class QrCodeConfiguration : IEntityTypeConfiguration<QrCode>
{
    public void Configure(EntityTypeBuilder<QrCode> builder)
    {
        builder.ToTable("QrCodes", table =>
        {
            table.HasCheckConstraint("CK_QrCodes_PublicCode",
                $"([QrCodeTypeCode] = '{SeedingConstants.QrCodeTypes.StaticCode}' AND [PublicCode] IS NULL) OR " +
                $"([QrCodeTypeCode] = '{SeedingConstants.QrCodeTypes.DynamicCode}' AND [PublicCode] IS NOT NULL AND LEN([PublicCode]) > 0)");
            table.HasCheckConstraint("CK_QrCodes_Deleted", "[DeletedAt] IS NULL OR [Active] = 0");
        });
        builder.HasKey(code => code.Id);

        builder.Property(code => code.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(code => code.OrganisationId).HasMaxLength(36).IsUnicode(false);
        builder.Property(code => code.QrCodeTypeCode).IsRequired().HasMaxLength(SeedingConstants.MaxCodeLength).IsUnicode(false)
            .UseCollation("Latin1_General_100_CI_AS");
        builder.Property(code => code.Name).HasMaxLength(200).IsUnicode().IsRequired();
        builder.Property(code => code.WebsiteUrl).HasMaxLength(2048).IsUnicode().IsRequired();
        builder.Property(code => code.PublicCode).HasMaxLength(64).IsUnicode(false);
        builder.Property(code => code.PublicCode).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(code => code.PublicCode).IsUnique()
            .HasFilter("[PublicCode] IS NOT NULL");

        builder.HasOne(code => code.Organisation)
            .WithMany()
            .HasForeignKey(code => code.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(code => code.Type)
            .WithMany()
            .HasForeignKey(code => new { code.QrCodeTypeId, code.QrCodeTypeCode })
            .HasPrincipalKey(type => new { type.Id, type.Code })
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}