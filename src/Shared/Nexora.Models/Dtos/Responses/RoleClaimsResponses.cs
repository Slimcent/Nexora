namespace Nexora.Models.Dtos.Responses;

public sealed class RoleResponse
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public long RoleTypeId { get; init; }
    public string RoleTypeCode { get; init; } = string.Empty;
    public bool Active { get; init; }
    public bool IsSystemDefined { get; init; }
    public long ClaimCount { get; init; }
    public long UserCount { get; init; }
}

public sealed class CreateRolesResponse
{
    public IReadOnlyList<RoleResponse> Created { get; init; } = [];
    public IReadOnlyList<SkippedRoleResponse> Skipped { get; init; } = [];
    public int CreatedCount => Created.Count;
    public int SkippedCount => Skipped.Count;
}

public sealed class SkippedRoleResponse
{
    public string? RoleId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
}

public sealed class UpdateRolesResponse
{
    public IReadOnlyList<RoleResponse> Updated { get; init; } = [];
    public IReadOnlyList<SkippedRoleResponse> Skipped { get; init; } = [];
    public int UpdatedCount => Updated.Count;
    public int SkippedCount => Skipped.Count;
}

public sealed class DeleteRolesResponse
{
    public IReadOnlyList<string> DeletedRoleIds { get; init; } = [];
    public IReadOnlyList<SkippedRoleResponse> Skipped { get; init; } = [];
    public int DeletedCount => DeletedRoleIds.Count;
    public int SkippedCount => Skipped.Count;
}

public sealed class ToggleRolesResponse
{
    public IReadOnlyList<RoleResponse> Toggled { get; init; } = [];
    public IReadOnlyList<SkippedRoleResponse> Skipped { get; init; } = [];
    public int ToggledCount => Toggled.Count;
    public int SkippedCount => Skipped.Count;
}

public sealed class AddUsersToRoleResponse
{
    public IReadOnlyList<string> AddedUserIds { get; init; } = [];
    public IReadOnlyList<string> AlreadyAssignedUserIds { get; init; } = [];
    public IReadOnlyList<SkippedUserResponse> Skipped { get; init; } = [];
}

public sealed class SkippedUserResponse
{
    public string UserId { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
}

public sealed class RemoveUsersFromRoleResponse
{
    public IReadOnlyList<string> UpdatedUserIds { get; init; } = [];
    public IReadOnlyList<SkippedUserResponse> Skipped { get; init; } = [];
    public int UpdatedCount => UpdatedUserIds.Count;
    public int SkippedCount => Skipped.Count;
}

public sealed class MenuClaimsResponse
{
    public string MenuId { get; init; } = string.Empty;
    public string Menu { get; init; } = string.Empty;
    public IReadOnlyList<string> Claims { get; init; } = [];
}

public sealed class UserMenuClaimsResponse
{
    public string MenuId { get; init; } = string.Empty;
    public string Menu { get; init; } = string.Empty;
    public IReadOnlyList<UserMenuClaimResponse> Claims { get; init; } = [];
}

public sealed class UserMenuClaimResponse
{
    public string Claim { get; init; } = string.Empty;
    public bool Inherited { get; init; }
    public bool Direct { get; init; }
    public bool BlackListed { get; init; }
}

public class AllUserMenuClaimsResponse
{
    public string MenuId { get; set; } = string.Empty;
    public string Menu { get; set; } = string.Empty;
    public IEnumerable<ClaimBlackListResponse> Claims { get; set; } = [];
}

public class ClaimBlackListResponse
{
    public string Claim { get; set; } = string.Empty;
    public bool BlackListed { get; set; }
}

public class ClaimMenuResponse
{
    public string Claim { get; set; } = string.Empty;
    public string? MenuId { get; set; }
    public bool BlackListed { get; set; }
}

public sealed class UserClaimResponse
{
    public string? MenuId { get; init; }
    public string Claim { get; init; } = string.Empty;
}

public sealed class EffectivePermissionsResponse
{
    public IReadOnlyList<string> Permissions { get; init; } = [];
    public IReadOnlyList<MenuClaimsResponse> PermissionsByMenu { get; init; } = [];
}

public sealed class PermissionResponse
{
    public string Id { get; set; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string ClaimValue { get; set; } = string.Empty;
    public bool Active { get; set; }
    public string RoleTypeCode { get; init; } = string.Empty;
    public bool ReservedForSuperAdmin { get; init; }
}

public class RouteNameResponse
{
    public string Name { get; set; } = string.Empty;
}