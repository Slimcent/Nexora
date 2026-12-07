using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> builder)
    {
        builder.ToTable("Addresses");
        builder.HasKey(address => address.Id);

        builder.Property(address => address.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(address => address.UserId).HasMaxLength(36).IsUnicode(false).IsRequired();
        builder.Property(address => address.Street).HasMaxLength(150).IsUnicode(false).IsRequired(false);
        builder.Property(address => address.HouseNumber).HasMaxLength(20).IsUnicode(false).IsRequired(false);
        builder.Property(address => address.AddressLine2).HasMaxLength(150).IsUnicode();
        builder.Property(address => address.City).HasMaxLength(100).IsUnicode();
        builder.Property(address => address.State).HasMaxLength(100).IsUnicode();
        builder.Property(address => address.PostalCode).HasMaxLength(20).IsUnicode(false);
        builder.Property(address => address.Country).HasMaxLength(100).IsUnicode();

        builder.HasIndex(address => address.UserId).IsUnique();

        builder.HasOne(address => address.User)
            .WithOne(user => user.Address)
            .HasForeignKey<Address>(address => address.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        TrackerProperties.Configure(builder);
    }
}
