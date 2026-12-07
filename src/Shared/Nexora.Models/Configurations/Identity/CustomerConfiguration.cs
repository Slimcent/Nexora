using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.HasKey(customer => customer.Id);

        builder.Property(customer => customer.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(customer => customer.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(customer => customer.DisplayName).HasMaxLength(120).IsUnicode();
        builder.HasIndex(customer => customer.UserId).IsUnique();

        builder.HasOne(customer => customer.User)
            .WithOne(user => user.Customer)
            .HasForeignKey<Customer>(customer => customer.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        TrackerProperties.Configure(builder);
    }
}
