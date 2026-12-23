using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Configurations.Identity;
using Nexora.Models.Entities.Payments;

namespace Nexora.Models.Configurations.Payments;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices", table =>
        {
            table.HasCheckConstraint("CK_Invoices_Amount", "[Amount] >= 0");
            table.HasCheckConstraint("CK_Invoices_DueAt", "[DueAt] IS NULL OR [DueAt] >= [IssuedAt]");
        });
        builder.HasKey(invoice => invoice.Id);

        builder.Property(invoice => invoice.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(invoice => invoice.SubscriptionId).HasMaxLength(36).IsUnicode(false);
        builder.Property(invoice => invoice.Number).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(invoice => invoice.Amount).HasColumnType("decimal(19,4)");
        builder.Property(invoice => invoice.CurrencyCode).HasColumnType("char(3)");
        builder.HasIndex(invoice => invoice.Number).IsUnique();

        builder.HasOne(invoice => invoice.Subscription)
            .WithMany(principal => principal.Invoices)
            .HasForeignKey(invoice => invoice.SubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(invoice => invoice.Status)
            .WithMany()
            .HasForeignKey(invoice => invoice.InvoiceStatusId)
            .OnDelete(DeleteBehavior.Restrict);

        TrackerProperties.Configure(builder);
    }
}