using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Extensions;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/roles")]
[Authorize(Policy = "Authorization")]
public sealed class RolesController : BaseController
{
    private readonly IRoleClaimService _roleClaimService;

    public RolesController(IRoleClaimService roleClaimService)
    {
        _roleClaimService = roleClaimService;
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("create-role", Name = "create-role")]
    [ApiDocumentation(RoleDocumentationKeys.CreateRole)]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest request)
    {
        Result<RoleResponse> result = await _roleClaimService.CreateRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("create-roles", Name = "create-roles")]
    [ApiDocumentation(RoleDocumentationKeys.CreateRoles)]
    public async Task<IActionResult> CreateRoles([FromBody] CreateRolesRequest request)
    {
        Result<CreateRolesResponse> result = await _roleClaimService.CreateRoles(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPut("update-role", Name = "update-role")]
    [ApiDocumentation(RoleDocumentationKeys.UpdateRole)]
    public async Task<IActionResult> UpdateRole([FromBody] UpdateRoleRequest request)
    {
        Result<RoleResponse> result = await _roleClaimService.UpdateRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPut("update-roles", Name = "update-roles")]
    [ApiDocumentation(RoleDocumentationKeys.UpdateRoles)]
    public async Task<IActionResult> UpdateRoles([FromBody] UpdateRolesRequest request)
    {
        Result<UpdateRolesResponse> result = await _roleClaimService.UpdateRoles(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpDelete("delete-role", Name = "delete-role")]
    [ApiDocumentation(RoleDocumentationKeys.DeleteRole)]
    public async Task<IActionResult> DeleteRole([FromQuery] RoleIdRequest request)
    {
        Result<bool> result = await _roleClaimService.DeleteRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpDelete("delete-roles", Name = "delete-roles")]
    [ApiDocumentation(RoleDocumentationKeys.DeleteRoles)]
    public async Task<IActionResult> DeleteRoles([FromBody] DeleteRolesRequest request)
    {
        Result<DeleteRolesResponse> result = await _roleClaimService.DeleteRoles(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-role", Name = "toggle-role")]
    [ApiDocumentation(RoleDocumentationKeys.ToggleRole)]
    public async Task<IActionResult> ToggleRole([FromBody] RoleIdRequest request)
    {
        Result<bool> result = await _roleClaimService.ToggleRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-roles", Name = "toggle-roles")]
    [ApiDocumentation(RoleDocumentationKeys.ToggleRoles)]
    public async Task<IActionResult> ToggleRoles([FromBody] ToggleRolesRequest request)
    {
        Result<ToggleRolesResponse> result = await _roleClaimService.ToggleRoles(request);
        return result.ToActionResult(HttpContext);
    }

    [HttpPost("add-user-to-role", Name = "add-user-to-role")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [ApiDocumentation(RoleDocumentationKeys.AddUserToRole)]
    public async Task<IActionResult> AddUserToRole([FromBody] AddUserToRoleRequest request)
    {
        Result<bool> result = await _roleClaimService.AddUserToRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpPost("add-users-to-role", Name = "add-users-to-role")]
    [ApiDocumentation(RoleDocumentationKeys.AddUsersToRole)]
    public async Task<IActionResult> AddUsersToRole([FromBody] AddUsersToRoleRequest request)
    {
        Result<AddUsersToRoleResponse> result = await _roleClaimService.AddUsersToRole(request);
        return result.ToActionResult(HttpContext);
    }

    [HttpPut("remove-user-from-role", Name = "remove-user-from-role")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [ApiDocumentation(RoleDocumentationKeys.RemoveUserFromRole)]
    public async Task<IActionResult> RemoveUserFromRole([FromBody] RemoveUserFromRoleRequest request)
    {
        Result<bool> result = await _roleClaimService.RemoveUserFromRole(request);
        return result.ToActionResult(HttpContext);
    }

    [HttpPut("remove-users-from-role", Name = "remove-users-from-role")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [ApiDocumentation(RoleDocumentationKeys.RemoveUsersFromRole)]
    public async Task<IActionResult> RemoveUsersFromRole([FromBody] RemoveUsersFromRoleRequest request)
    {
        Result<RemoveUsersFromRoleResponse> result = await _roleClaimService.RemoveUsersFromRole(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-role-by-user-id", Name = "get-role-by-user-id")]
    [ApiDocumentation(RoleDocumentationKeys.GetRoleByUserId)]
    public async Task<IActionResult> GetRoleByUserId([FromQuery] UserRequest request)
    {
        Result<RoleResponse> result = await _roleClaimService.GetRoleByUserId(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-user-roles", Name = "get-user-roles")]
    [ApiDocumentation(RoleDocumentationKeys.GetUserRoles)]
    public async Task<IActionResult> GetUserRoles([FromQuery] UserRequest request)
    {
        Result<List<RoleResponse>> result = await _roleClaimService.GetUserRoles(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("all-roles", Name = "all-roles")]
    [ApiDocumentation(RoleDocumentationKeys.GetRoles)]
    public async Task<IActionResult> GetRoles()
    {
        Result<List<RoleResponse>> result = await _roleClaimService.GetRoles();
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-roles-page", Name = "get-roles-page")]
    [ApiDocumentation(RoleDocumentationKeys.GetRolesByCursor)]
    public async Task<IActionResult> GetRolesByCursor([FromQuery] GetRolesCursorRequest request)
    {
        Result<CursorPagedResponse<RoleResponse>> result = await _roleClaimService.GetRolesByCursor(request);
        return result.ToActionResult(HttpContext);
    }
}