using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Payments;

namespace Nexora.Models.Configurations.Payments;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", table =>
        {
            table.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_Payments_CompletedAt", "[CompletedAt] IS NULL OR [CompletedAt] >= [AttemptedAt]");
        });
        builder.HasKey(payment => payment.Id);

        builder.Property(payment => payment.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(payment => payment.InvoiceId).HasMaxLength(36).IsUnicode(false);
        builder.Property(payment => payment.Provider).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(payment => payment.ProviderReference).HasMaxLength(128).IsUnicode(false);
        builder.Property(payment => payment.Amount).HasColumnType("decimal(19,4)");
        builder.Property(payment => payment.CurrencyCode).HasColumnType("char(3)");
        builder.HasIndex(payment => new { payment.Provider, payment.ProviderReference }).IsUnique()
            .HasFilter("[ProviderReference] IS NOT NULL");

        builder.HasOne(payment => payment.Invoice)
            .WithMany()
            .HasForeignKey(payment => payment.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(payment => payment.Status)
            .WithMany()
            .HasForeignKey(payment => payment.PaymentStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}
