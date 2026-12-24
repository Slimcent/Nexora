using Nexora.Api.Documentation.Definitions.Keys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Extensions;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Results;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;
using Nexora.Models.Pagination;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/staff")]
public sealed class StaffController(IStaffService staffService) : BaseController
{
    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("create-staff", Name = "create-staff")]
    [ApiDocumentation(StaffDocumentationKeys.CreateStaff)]
    public async Task<IActionResult> CreateStaff([FromBody] CreateStaffRequest request)
    {
        Result<string> result = await staffService.CreateStaff(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("update-staff", Name = "update-staff")]
    [ApiDocumentation(StaffDocumentationKeys.UpdateStaff)]
    public async Task<IActionResult> UpdateStaff([FromBody] UpdateStaffRequest request)
    {
        Result<string> result = await staffService.UpdateStaff(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-staff-status", Name = "toggle-staff-status")]
    [ApiDocumentation(StaffDocumentationKeys.ToggleStaffStatus)]
    public async Task<IActionResult> ToggleStaffStatus([FromBody] ToggleStaffStatusRequest request)
    {
        Result<string> result = await staffService.ToggleStaffStatus(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-staff", Name = "get-staff")]
    [ApiDocumentation(StaffDocumentationKeys.GetStaff)]
    public async Task<IActionResult> GetStaff([FromQuery] GetStaffRequest request)
    {
        Result<StaffDetailsResponse> result = await staffService.GetStaff(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPost("create-staffs", Name = "create-staffs")]
    [ApiDocumentation(StaffDocumentationKeys.CreateStaffs)]
    public async Task<IActionResult> CreateStaffs([FromBody] List<CreateStaffRequest> request)
    {
        Result<string> result = await staffService.CreateStaffs(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-staffs", Name = "get-staffs")]
    [ApiDocumentation(StaffDocumentationKeys.GetStaffs)]
    public async Task<IActionResult> GetStaffs([FromQuery] GetStaffsRequest request)
    {
        Result<PagedResponse<StaffDetailsResponse>> result = await staffService.GetStaffs(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-staff-statistics", Name = "get-staff-statistics")]
    [ApiDocumentation(StaffDocumentationKeys.GetStaffStatistics)]
    public async Task<IActionResult> GetStaffStatistics()
    {
        Result<StaffStatisticsResponse> result = await staffService.GetStaffStatistics();
        return result.ToActionResult(HttpContext);
    }
}