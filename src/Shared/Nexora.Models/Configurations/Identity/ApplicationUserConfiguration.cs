using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.ToTable("AspNetUsers");
        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(user => user.FirstName).IsRequired().HasMaxLength(100).IsUnicode();
        builder.Property(user => user.LastName).IsRequired().HasMaxLength(100).IsUnicode();
        builder.Property(user => user.UserName).HasMaxLength(256).IsUnicode();
        builder.Property(user => user.NormalizedUserName).HasMaxLength(256).IsUnicode();
        builder.Property(user => user.Email).HasMaxLength(256).IsUnicode();
        builder.Property(user => user.RecoveryEmail).HasMaxLength(256).IsUnicode();
        builder.Property(user => user.NormalizedEmail).HasMaxLength(256).IsUnicode();
        builder.Property(user => user.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasIndex(user => user.NormalizedUserName).HasDatabaseName("UserNameIndex").IsUnique();
        builder.HasIndex(user => user.NormalizedEmail).HasDatabaseName("EmailIndex");

        builder.HasOne(user => user.UserType)
            .WithMany()
            .HasForeignKey(user => user.UserTypeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(user => user.Logins)
            .WithOne()
            .HasForeignKey(login => login.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(user => user.Gender)
            .WithMany()
            .HasForeignKey(user => user.GenderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(user => user.Tokens)
            .WithOne()
            .HasForeignKey(token => token.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        TrackerProperties.Configure(builder);
    }
}