using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Nexora.Models.Configurations.Identity;

public class IdentityUserTokenConfiguration : IEntityTypeConfiguration<IdentityUserToken<string>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<string>> builder)
    {
        builder.ToTable("AspNetUserTokens");
        builder.HasKey(token => new { token.UserId, token.LoginProvider, token.Name });

        builder.Property(token => token.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(token => token.LoginProvider).HasMaxLength(128).IsUnicode();
        builder.Property(token => token.Name).HasMaxLength(128).IsUnicode();
    }
}
