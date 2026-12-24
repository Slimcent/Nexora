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
[Route("api/user")]
public sealed class UserController(IUserService userService) : BaseController
{
    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-users", Name = "get-users")]
    [ApiDocumentation(UserDocumentationKeys.GetUsers)]
    public async Task<IActionResult> GetUsers([FromQuery] GetUsersRequest request)
    {
        Result<PagedResponse<UserResponse>> result = await userService.GetUsers(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-user", Name = "get-user")]
    [ApiDocumentation(UserDocumentationKeys.GetUser)]
    public async Task<IActionResult> GetUser([FromQuery] GetUserRequest request)
    {
        Result<UserResponse> result = await userService.GetUser(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-user-statistics", Name = "get-user-statistics")]
    [ApiDocumentation(UserDocumentationKeys.GetUserStatistics)]
    public async Task<IActionResult> GetUserStatistics()
    {
        Result<UserStatisticsResponse> result = await userService.GetUserStatistics();
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-user-status", Name = "toggle-user-status")]
    [ApiDocumentation(UserDocumentationKeys.ToggleUserStatus)]
    public async Task<IActionResult> ToggleUserStatus([FromBody] GetUserRequest request)
    {
        Result<string> result = await userService.ToggleUserStatus(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-users-status", Name = "toggle-users-status")]
    [ApiDocumentation(UserDocumentationKeys.ToggleUsersStatus)]
    public async Task<IActionResult> ToggleUsersStatus([FromBody] ToggleUsersStatusRequest request)
    {
        Result<ToggleUsersStatusResponse> result = await userService.ToggleUsersStatus(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("unlock-user", Name = "unlock-user")]
    [ApiDocumentation(UserDocumentationKeys.UnlockUser)]
    public async Task<IActionResult> UnlockUser([FromBody] GetUserRequest request)
    {
        Result<string> result = await userService.UnlockUser(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("unlock-users", Name = "unlock-users")]
    [ApiDocumentation(UserDocumentationKeys.UnlockUsers)]
    public async Task<IActionResult> UnlockUsers([FromBody] UnlockUsersRequest request)
    {
        Result<UnlockUsersResponse> result = await userService.UnlockUsers(request);
        return result.ToActionResult(HttpContext);
    }
}