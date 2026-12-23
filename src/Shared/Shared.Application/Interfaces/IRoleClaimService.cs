using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Results;
using Nexora.Models.Pagination;

namespace Shared.Application.Interfaces;

public interface IRoleClaimService
{
    Task ValidateRoleById(string roleId);
    Task<Result<RoleResponse>> CreateRole(CreateRoleRequest request);
    Task<Result<CreateRolesResponse>> CreateRoles(CreateRolesRequest request);
    Task<Result<RoleResponse>> UpdateRole(UpdateRoleRequest request);
    Task<Result<UpdateRolesResponse>> UpdateRoles(UpdateRolesRequest request);
    Task<Result<bool>> DeleteRole(RoleIdRequest request);
    Task<Result<DeleteRolesResponse>> DeleteRoles(DeleteRolesRequest request);
    Task<Result<bool>> ToggleRole(RoleIdRequest request);
    Task<Result<ToggleRolesResponse>> ToggleRoles(ToggleRolesRequest request);
    Task<Result<bool>> AddUserToRole(AddUserToRoleRequest request);
    Task<Result<AddUsersToRoleResponse>> AddUsersToRole(AddUsersToRoleRequest request);
    Task<Result<bool>> RemoveUserFromRole(RemoveUserFromRoleRequest request);
    Task<Result<RemoveUsersFromRoleResponse>> RemoveUsersFromRole(RemoveUsersFromRoleRequest request);
    Task<Result<RoleResponse>> GetRoleByUserId(UserRequest request);
    Task<Result<List<RoleResponse>>> GetUserRoles(UserRequest request);
    Task<Result<PagedResponse<RoleResponse>>> GetRoles(GetRoleRequest request);
    Task<Result<List<RoleResponse>>> GetRoles();
    Task<Result<CursorPagedResponse<RoleResponse>>> GetRolesByCursor(GetRolesCursorRequest request);
    Task<Result<List<MenuClaimsResponse>>> GetRoleClaims(RoleIdRequest request);
    Task<Result<bool>> UpdateRoleClaims(UpdateRoleClaimsRequest request);
    Task<Result<List<string>>> GetUserClaims(GetUserClaimsRequest request);
    Task<Result<List<AllUserMenuClaimsResponse>>> GetAllClaims(UserRequest request);
    Task<Result<bool>> UpdateUserClaims(UpdateClaimsRequest request);
    Task<Result<List<MenuClaimsResponse>>> GetAllClaims();
    Task<Result<List<PermissionResponse>>> GetPermissions(GetPermissionRequest request);
    Task<Result<List<RouteNameResponse>>> GetRouteNames();
    Task<Result<bool>> BlacklistOrganisationClaims(OrganisationClaimsBlacklistRequest request);
    Task<Result<bool>> RemoveOrganisationClaimsBlacklist(OrganisationClaimsBlacklistRequest request);
}
