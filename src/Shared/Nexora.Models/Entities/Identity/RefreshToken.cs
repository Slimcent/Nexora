using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class RefreshToken : IAuditable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserId { get; set; } = string.Empty;
    public string TokenFamilyId { get; set; } = string.Empty;
    public string? ReplacedByTokenId { get; set; }
    public byte[] TokenHash { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedByUserId { get; set; }
    public string? RevocationReason { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public RefreshToken? ReplacedByToken { get; set; }
}