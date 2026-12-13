namespace Nexora.Models.Dtos.Responses;

/// <summary>Represents a menu and its claim information.</summary>
public sealed class MenuResponse
{
    /// <summary>Gets the menu identifier.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the menu display name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the menu position in display order.</summary>
    public int OrderId { get; init; }

    /// <summary>Gets the number of menu claims within the requested scope.</summary>
    public long ClaimCount { get; init; }

    /// <summary>Gets whether the menu is active.</summary>
    public bool Active { get; init; }

    /// <summary>Gets or sets the associated claims when requested.</summary>
    public List<MenuClaimResponse> Claims { get; set; } = [];
}

/// <summary>Represents an association between a menu, a claim and a role type.</summary>
public class MenuClaimResponse
{
    /// <summary>Gets or sets the menu claim identifier.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the claim value presented to clients.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the role type of the association.</summary>
    public long RoleTypeId { get; set; }

    /// <summary>Gets or sets whether the association is active.</summary>
    public bool Active { get; set; }
}