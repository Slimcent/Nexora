using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Extensions;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Results;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/claims")]
public sealed class ClaimsController : BaseController
{
    private readonly IRoleClaimService _roleClaimService;

    public ClaimsController(IRoleClaimService roleClaimService)
    {
        _roleClaimService = roleClaimService;
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpGet("get-role-claims", Name = "get-role-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.GetRoleClaims)]
    public async Task<IActionResult> GetRoleClaims([FromQuery] RoleIdRequest request)
    {
        Result<List<MenuClaimsResponse>> result = await _roleClaimService.GetRoleClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpPatch("update-role-claims", Name = "update-role-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.UpdateRoleClaims)]
    public async Task<IActionResult> UpdateRoleClaims([FromBody] UpdateRoleClaimsRequest request)
    {
        Result<bool> result = await _roleClaimService.UpdateRoleClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpGet("get-user-claims", Name = "get-user-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.GetUserClaims)]
    public async Task<IActionResult> GetUserClaims([FromQuery] GetUserClaimsRequest request)
    {
        Result<List<string>> result = await _roleClaimService.GetUserClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpGet("get-all-user-claims", Name = "get-all-user-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.GetAllClaimsForUser)]
    public async Task<IActionResult> GetAllClaimsForUser([FromQuery] UserRequest request)
    {
        Result<List<AllUserMenuClaimsResponse>> result = await _roleClaimService.GetAllClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpPut("replace-user-claims", Name = "replace-user-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.ReplaceUserClaims)]
    public async Task<IActionResult> ReplaceUserClaims([FromBody] UpdateClaimsRequest request)
    {
        Result<bool> result = await _roleClaimService.UpdateUserClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpPatch("add-user-claims", Name = "add-user-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.AddUserClaims)]
    public async Task<IActionResult> AddUserClaims([FromBody] UpdateClaimsRequest request)
    {
        Result<bool> result = await _roleClaimService.UpdateUserClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-all-claims", Name = "get-all-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.GetAllClaims)]
    public async Task<IActionResult> GetAllClaims()
    {
        Result<List<MenuClaimsResponse>> result = await _roleClaimService.GetAllClaims();
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-all-permissions", Name = "get-all-permissions")]
    [ApiDocumentation(PermissionDocumentationKeys.GetPermissions)]
    public async Task<IActionResult> GetPermissions([FromQuery] GetPermissionRequest request)
    {
        Result<List<PermissionResponse>> result = await _roleClaimService.GetPermissions(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-route-names", Name = "get-route-names")]
    [ApiDocumentation(ClaimsDocumentationKeys.GetRouteNames)]
    public async Task<IActionResult> GetRouteNames()
    {
        Result<List<RouteNameResponse>> result = await _roleClaimService.GetRouteNames();
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpPost("blacklist-organisation-claims", Name = "blacklist-organisation-claims")]
    [ApiDocumentation(ClaimsDocumentationKeys.BlacklistOrganisationClaims)]
    public async Task<IActionResult> BlacklistOrganisationClaims([FromBody] OrganisationClaimsBlacklistRequest request)
    {
        Result<bool> result = await _roleClaimService.BlacklistOrganisationClaims(request);
        return result.ToActionResult(HttpContext);
    }

    [AuthorizationScope(AuthorizationScope.Both)]
    [Authorize(Policy = "Authorization")]
    [HttpDelete("remove-organisation-claims-blacklist", Name = "remove-organisation-claims-blacklist")]
    [ApiDocumentation(ClaimsDocumentationKeys.RemoveOrganisationClaimsBlacklist)]
    public async Task<IActionResult> RemoveOrganisationClaimsBlacklist([FromBody] OrganisationClaimsBlacklistRequest request)
    {
        Result<bool> result = await _roleClaimService.RemoveOrganisationClaimsBlacklist(request);
        return result.ToActionResult(HttpContext);
    }
}
