using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.Shared;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Entities.SubscriptionManagement;

public class Organisation : ITracker, IAuditable
{
    //Represents a company registered on Nexora

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<OrganisationMembership> Memberships { get; set; } = new List<OrganisationMembership>();
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
    public ICollection<OrganisationInvitation> Invitations { get; set; } = new List<OrganisationInvitation>();
    public ICollection<QrCode> QrCodes { get; set; } = new List<QrCode>();
    public ICollection<UserClaimBlacklist> ClaimBlacklist { get; set; } = new List<UserClaimBlacklist>();
    public ICollection<IdempotencyRecord> IdempotencyRecords { get; set; } = new List<IdempotencyRecord>();
    public OrganisationQrUsage? QrUsage { get; set; }
}
