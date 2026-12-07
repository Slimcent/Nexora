using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Configurations.Identity;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens", table =>
        {
            table.HasCheckConstraint("CK_RefreshTokens_Expiry", "[ExpiresAt] > [CreatedAt]");
            table.HasCheckConstraint("CK_RefreshTokens_Revocation", "([RevokedAt] IS NULL OR [RevokedAt] >= [CreatedAt]) AND ([ReplacedByTokenId] IS NULL OR ([ReplacedByTokenId] <> [Id] AND [RevokedAt] IS NOT NULL))");
        });
        builder.HasKey(token => token.Id);

        builder.Property(token => token.Id).HasMaxLength(36).IsUnicode(false).ValueGeneratedNever();
        builder.Property(token => token.UserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(token => token.TokenFamilyId).HasMaxLength(36).IsUnicode(false);
        builder.Property(token => token.ReplacedByTokenId).HasMaxLength(36).IsUnicode(false);
        builder.Property(token => token.RevokedByUserId).HasMaxLength(36).IsUnicode(false);
        builder.Property(token => token.RevocationReason).HasMaxLength(200).IsUnicode();
        builder.Property(token => token.TokenHash).HasColumnType("binary(32)");

        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => token.ExpiresAt);
        builder.HasAlternateKey(token => new { token.UserId, token.TokenFamilyId, token.Id });
        builder.HasIndex(token => new { token.UserId, token.TokenFamilyId, token.ReplacedByTokenId }).IsUnique()
            .HasFilter("[ReplacedByTokenId] IS NOT NULL");

        builder.HasOne(token => token.User)
            .WithMany(user => user.RefreshTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(token => token.ReplacedByToken)
            .WithMany()
            .HasForeignKey(token => new { token.UserId, token.TokenFamilyId, token.ReplacedByTokenId })
            .HasPrincipalKey(token => new { token.UserId, token.TokenFamilyId, token.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
