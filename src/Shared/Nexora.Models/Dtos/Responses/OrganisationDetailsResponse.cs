namespace Nexora.Models.Dtos.Responses;

public sealed class OrganisationDetailsResponse
{
    public string OrganisationId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<OrganisationMemberResponse> Members { get; set; } = [];
    public OrganisationMembershipStatistics MembershipStatistics { get; set; } = new(0, 0, 0, 0, 0, 0);
    public OrganisationSubscriptionResponse? CurrentSubscription { get; set; }
    public OrganisationQrUsageResponse? QrUsage { get; set; }
    public long InvitationCount { get; set; }
}

public sealed record OrganisationMembershipStatistics(int TotalMembers, int ActiveMembers, int InactiveMembers, int TotalOwners, int TotalAdmins, int TotalRegularMembers);

public sealed class OrganisationMemberResponse
{
    public string MembershipId { get; set; } = string.Empty;
    public string OrganisationId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string RoleId { get; set; } = string.Empty;
    public string? RoleName { get; set; }
    public string RoleCode { get; set; } = string.Empty;
    public bool MembershipActive { get; set; }
    public bool IsCurrent { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class OrganisationSubscriptionResponse
{
    public string SubscriptionId { get; set; } = string.Empty;
    public string PlanId { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public string PlanCode { get; set; } = string.Empty;
    public string SubscriptionStatus { get; set; } = string.Empty;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public bool IsCurrent { get; set; }
    public bool Active { get; set; }
    public OrganisationPlanEntitlementResponse? Entitlement { get; set; }
}

public sealed class OrganisationPlanEntitlementResponse
{
    public long? MaxStaticQrCodes { get; set; }
    public long? MaxDynamicQrCodes { get; set; }
    public bool AdvancedAnalyticsEnabled { get; set; }
}

public sealed class OrganisationQrUsageResponse
{
    public long StaticQrCount { get; set; }
    public long DynamicQrCount { get; set; }
    public decimal TotalQrCount => (decimal)StaticQrCount + DynamicQrCount;
    public long? MaxStaticQrCodes { get; set; }
    public long? MaxDynamicQrCodes { get; set; }
    public long? RemainingStaticQrCodes => MaxStaticQrCodes is long limit ? Math.Max(0, limit - StaticQrCount) : null;
    public long? RemainingDynamicQrCodes => MaxDynamicQrCodes is long limit ? Math.Max(0, limit - DynamicQrCount) : null;
}

public sealed class UserOrganisationResponse
{
    public string OrganisationId { get; init; } = string.Empty;
    public string OrganisationName { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string MembershipId { get; init; } = string.Empty;
    public string RoleId { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string RoleCode { get; init; } = string.Empty;
    public bool IsCurrent { get; init; }
}

public sealed class OrganisationResponse
{
    public string OrganisationId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Active { get; set; }
    public int TotalMembers { get; set; }
    public int ActiveMembers { get; set; }
    public string? PlanId { get; set; }
    public string? PlanName { get; set; }
    public string? SubscriptionStatus { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<OrganisationMemberResponse> Members { get; set; } = [];
}

public sealed class OrganisationStatisticsResponse
{
    public long TotalOrganisations { get; set; }
    public long ActiveOrganisations { get; set; }
    public long InactiveOrganisations { get; set; }
    public long TotalMembers { get; set; }
    public long ActiveMembers { get; set; }
    public long InactiveMembers { get; set; }
    public long TotalOwners { get; set; }
    public long TotalAdmins { get; set; }
    public long TotalRegularMembers { get; set; }
    public long OrganisationsRegisteredToday { get; set; }
    public long OrganisationsRegisteredThisMonth { get; set; }
    public long OrganisationsRegisteredThisYear { get; set; }
}