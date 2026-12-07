using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Nexora.Models.Configurations.Identity;

public class IdentityUserLoginConfiguration : IEntityTypeConfiguration<IdentityUserLogin<string>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<string>> builder)
    {
        builder.ToTable("AspNetUserLogins");
        builder.HasKey(login => new { login.LoginProvider, login.ProviderKey });

        builder.Property(login => login.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(login => login.LoginProvider).HasMaxLength(128).IsUnicode();
        builder.Property(login => login.ProviderKey).HasMaxLength(128).IsUnicode();
    }
}
