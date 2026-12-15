using Nexora.Models.Constants;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Interfaces;
using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests;

public sealed class CreateRoleRequest : IRoleDetailsRequest
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public long RoleTypeId { get; set; }
}

public sealed class CreateRolesRequest
{
    public List<CreateRoleRequest> Roles { get; set; } = [];
}

public sealed class UpdateRoleRequest : IRoleDetailsRequest
{
    public string RoleId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long RoleTypeId { get; set; }
}

public sealed class UpdateRolesRequest
{
    public List<UpdateRoleRequest> Roles { get; set; } = [];
}

public sealed class DeleteRolesRequest
{
    public List<string> RoleIds { get; set; } = [];
}

public sealed class ToggleRolesRequest
{
    public List<string> RoleIds { get; set; } = [];
}

public sealed class RoleIdRequest : ISharedAuthorizationRequest
{
    public string RoleId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
}

public sealed class RoleRequest : RequestParameters
{
    public RoleRequest()
    {
        OrderBy = nameof(ApplicationRole.Name);
    }

    public bool? Active { get; set; }
    public long? RoleTypeId { get; set; }
}

public sealed class GetRoleRequest : RequestParameters
{
    public GetRoleRequest()
    {
        OrderBy = nameof(RoleResponse.Name);
    }

    public bool? Active { get; set; }
    public long? RoleTypeId { get; set; }
}

public sealed class GetRolesCursorRequest
{
    public string? Cursor { get; set; }
    public int PageSize { get; set; } = AppConstants.Pagination.DefaultPageSize;
    public string? OrderBy { get; set; }
    public bool Descending { get; set; }
    public string? SearchTerm { get; set; }
    public bool? Active { get; set; }
    public long? RoleTypeId { get; set; }
}

public sealed class AddUserToRoleRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
}

public sealed class AddUsersToRoleRequest : ISharedAuthorizationRequest
{
    public string RoleId { get; set; } = string.Empty;
    public List<string> UserIds { get; set; } = [];
    public string? OrganisationId { get; set; }
}

public sealed class RemoveUserFromRoleRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string NewRoleId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
}

public sealed class RemoveUsersFromRoleRequest : ISharedAuthorizationRequest
{
    public string RoleId { get; set; } = string.Empty;
    public string NewRoleId { get; set; } = string.Empty;
    public List<string> UserIds { get; set; } = [];
    public string? OrganisationId { get; set; }
}

public sealed class GetUserClaimsRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public long RoleTypeId { get; set; }
    public string? OrganisationId { get; set; }
}

public sealed class UpdateRoleClaimsRequest : ISharedAuthorizationRequest
{
    public string RoleId { get; set; } = string.Empty;
    public long RoleTypeId { get; set; }
    public string? OrganisationId { get; set; }
    public List<MenuClaimsRequest> Menus { get; set; } = [];
}

public class EditClaimsRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
    public IEnumerable<MenuClaimRequest> Menus { get; set; } = [];
}

public class MenuClaimRequest
{
    public string MenuId { get; set; } = string.Empty;
    public string Menu { get; set; } = string.Empty;
    public IList<string> Claims { get; set; } = [];
}

public class UpdateClaimsRequest : ISharedAuthorizationRequest
{
    public string UserId { get; set; } = string.Empty;
    public string? OrganisationId { get; set; }
    public IEnumerable<MenuClaimRequest> Menus { get; set; } = [];
}

public class GetPermissionRequest
{
    public int? RoleTypeId { get; set; }
    public bool? Active { get; set; }
}

public sealed class MenuClaimsRequest
{
    public string MenuId { get; set; } = string.Empty;
    public List<string> Claims { get; set; } = [];
}

public sealed class MenuClaims
{
    public string MenuId { get; set; } = string.Empty;
    public IReadOnlyList<string> Claims { get; set; } = [];
}

public sealed class UpdateUserClaimsRequest
{
    public string UserId { get; set; } = string.Empty;
    public IReadOnlyList<UserMenuClaims> Menus { get; set; } = [];
}

public sealed class UserMenuClaims
{
    public string MenuId { get; set; } = string.Empty;
    public IReadOnlyList<UserMenuClaim>? Claims { get; set; }
}

public sealed class UserMenuClaim
{
    public string Claim { get; set; } = string.Empty;
    public bool? BlackListed { get; set; }
}