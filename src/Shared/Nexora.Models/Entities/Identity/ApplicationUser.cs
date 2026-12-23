using Nexora.Models.Entities.SubscriptionManagement;
using Microsoft.AspNetCore.Identity;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.Identity;

public class ApplicationUser : IdentityUser<string>, ITracker, IAuditable
{
    public override string Id { get; set; } = Guid.NewGuid().ToString();
    public long UserTypeId { get; set; }
    public long? GenderId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? RecoveryEmail { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Staff? Staff { get; set; }
    public UserType UserType { get; set; } = null!;
    public Gender? Gender { get; set; }
    public Customer? Customer { get; set; }
    public Address? Address { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<ApplicationUserClaim> Claims { get; set; } = new List<ApplicationUserClaim>();
    public ICollection<ApplicationUserRole> UserRoles { get; set; } = new List<ApplicationUserRole>();
    public ICollection<IdentityUserLogin<string>> Logins { get; set; } = new List<IdentityUserLogin<string>>();
    public ICollection<IdentityUserToken<string>> Tokens { get; set; } = new List<IdentityUserToken<string>>();
    public ICollection<OrganisationMembership> OrganisationMemberships { get; set; } = new List<OrganisationMembership>();
}