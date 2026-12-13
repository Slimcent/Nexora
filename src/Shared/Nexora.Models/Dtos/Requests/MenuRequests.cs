using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests;

/// <summary>Specifies the display name for a new or existing menu.</summary>
public class CreateUpdateMenuRequest
{
    private string _name = string.Empty;

    /// <summary>Gets or sets the display name, with surrounding whitespace removed.</summary>
    public string Name { get => _name; set => _name = value?.Trim() ?? string.Empty; }
}

/// <summary>Identifies claims to add, delete or toggle within one menu and role type.</summary>
public class AddClaimsToMenuRequest
{
    /// <summary>Gets or sets the identifier of the menu.</summary>
    public string MenuId { get; set; } = string.Empty;

    /// <summary>Gets or sets the role type that owns the claim associations.</summary>
    public long RoleTypeId { get; set; }

    private List<string> _claims = [];

    /// <summary>Gets or sets the claim values, with surrounding whitespace removed.</summary>
    public List<string> Claims
    {
        get => _claims;
        set => _claims = value is null ? [] : value.Select(x => x?.Trim()!).ToList();
    }
}

/// <summary>Specifies filters for an unpaginated menu claim list.</summary>
public class GetMenuClaimsRequest
{
    /// <summary>Gets or sets the identifier of the menu.</summary>
    public string MenuId { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional role type filter.</summary>
    public long? RoleTypeId { get; set; }

    /// <summary>Gets or sets the optional activation status filter.</summary>
    public bool? Active { get; set; }
}

/// <summary>Specifies filters and pagination for a menu list.</summary>
public class MenuRequest : RequestParameters
{
    /// <summary>Initialises a menu request ordered by name.</summary>
    public MenuRequest()
    {
        OrderBy = "name";
    }

    /// <summary>Gets or sets the optional activation status filter.</summary>
    public bool? Active { get; set; }

    /// <summary>Gets or sets the optional role type filter.</summary>
    public long? RoleTypeId { get; set; }

    /// <summary>Gets or sets the normalised text used to filter results.</summary>
    public override string? SearchTerm { get => base.SearchTerm; set => base.SearchTerm = value?.Trim(); }
}

/// <summary>Specifies the menu and pagination for a claim search.</summary>
public class MenuAndClaimRequest : RequestParameters
{
    /// <summary>Gets or sets the identifier of the menu.</summary>
    public string MenuId { get; set; } = string.Empty;

    /// <summary>Gets or sets the normalised text used to filter results.</summary>
    public override string? SearchTerm { get => base.SearchTerm; set => base.SearchTerm = value?.Trim(); }
}

/// <summary>Identifies the menu targeted by an operation.</summary>
public class MenuIdRequest
{
    /// <summary>Gets or sets the identifier of the menu.</summary>
    public string MenuId { get; set; } = string.Empty;
}

/// <summary>Specifies the claim values used to select visible menu names.</summary>
public class MenuItemsRequest
{
    private List<string> _claims = [];

    /// <summary>Gets or sets the claim values, with surrounding whitespace removed.</summary>
    public List<string> Claims
    {
        get => _claims;
        set => _claims = value is null ? [] : value.Select(x => x?.Trim()!).ToList();
    }
}