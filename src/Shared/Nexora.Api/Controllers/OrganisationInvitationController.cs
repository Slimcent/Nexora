using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Extensions;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Nexora.Models.Enums;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/organisation-invitation")]
public sealed class OrganisationInvitationController(IOrganisationInvitationService invitationService) : BaseController
{
    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpPost(AppConstants.InvitationEndpoints.CreateInvitation, Name = AppConstants.InvitationEndpoints.CreateInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.CreateInvitation)]
    public async Task<IActionResult> CreateInvitation([FromBody] CreateInvitationRequest request)
    {
        Result<string> result = await invitationService.CreateInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpPost(AppConstants.InvitationEndpoints.CreateInvitations, Name = AppConstants.InvitationEndpoints.CreateInvitations)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.CreateInvitations)]
    public async Task<IActionResult> CreateInvitations([FromBody] CreateInvitationsRequest request)
    {
        Result<int> result = await invitationService.CreateInvitations(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpGet(AppConstants.InvitationEndpoints.GetInvitation, Name = AppConstants.InvitationEndpoints.GetInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetInvitation)]
    public async Task<IActionResult> GetInvitation([FromQuery] GetInvitationRequest request)
    {
        Result<OrganisationInvitationResponse> result = await invitationService.GetInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpGet(AppConstants.InvitationEndpoints.GetInvitations, Name = AppConstants.InvitationEndpoints.GetInvitations)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetInvitations)]
    public async Task<IActionResult> GetInvitations([FromQuery] GetInvitationsRequest request)
    {
        Result<PagedResponse<OrganisationInvitationResponse>> result = await invitationService.GetInvitations(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpGet(AppConstants.InvitationEndpoints.GetMyInvitations, Name = AppConstants.InvitationEndpoints.GetMyInvitations)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetMyInvitations)]
    public async Task<IActionResult> GetMyInvitations([FromQuery] GetUserInvitationsRequest request)
    {
        if (request.UserId is not null)
        {
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("User ID must be omitted when retrieving your own invitations.").ToActionResult(HttpContext);
        }

        Result<PagedResponse<OrganisationInvitationResponse>> result = await invitationService.GetUserInvitations(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet(AppConstants.InvitationEndpoints.GetUserInvitations, Name = AppConstants.InvitationEndpoints.GetUserInvitations)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetUserInvitations)]
    public async Task<IActionResult> GetUserInvitations([FromQuery] GetUserInvitationsRequest request)
    {
        if (request.UserId is null)
        {
            return Result<PagedResponse<OrganisationInvitationResponse>>.ValidationError("Provide a valid user ID.").ToActionResult(HttpContext);
        }

        Result<PagedResponse<OrganisationInvitationResponse>> result = await invitationService.GetUserInvitations(request);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost(AppConstants.InvitationEndpoints.ValidateInvitation, Name = AppConstants.InvitationEndpoints.ValidateInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.ValidateInvitation)]
    public async Task<IActionResult> ValidateInvitation([FromBody] InvitationTokenRequest request)
    {
        Result<ValidateInvitationResponse> result = await invitationService.ValidateInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost(AppConstants.InvitationEndpoints.AcceptInvitation, Name = AppConstants.InvitationEndpoints.AcceptInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.AcceptInvitation)]
    public async Task<IActionResult> AcceptInvitation([FromBody] AcceptInvitationRequest request)
    {
        Result<string> result = await invitationService.AcceptInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [AllowAnonymous]
    [HttpPost(AppConstants.InvitationEndpoints.DeclineInvitation, Name = AppConstants.InvitationEndpoints.DeclineInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.DeclineInvitation)]
    public async Task<IActionResult> DeclineInvitation([FromBody] InvitationTokenRequest request)
    {
        Result<string> result = await invitationService.DeclineInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpPatch(AppConstants.InvitationEndpoints.RevokeInvitation, Name = AppConstants.InvitationEndpoints.RevokeInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.RevokeInvitation)]
    public async Task<IActionResult> RevokeInvitation([FromBody] InvitationIdRequest request)
    {
        Result<string> result = await invitationService.RevokeInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpPatch(AppConstants.InvitationEndpoints.ResendInvitation, Name = AppConstants.InvitationEndpoints.ResendInvitation)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.ResendInvitation)]
    public async Task<IActionResult> ResendInvitation([FromBody] InvitationIdRequest request)
    {
        Result<string> result = await invitationService.ResendInvitation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpGet(AppConstants.InvitationEndpoints.GetInvitationStatistics, Name = AppConstants.InvitationEndpoints.GetInvitationStatistics)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetInvitationStatistics)]
    public async Task<IActionResult> GetInvitationStatistics([FromQuery] GetInvitationStatisticsRequest request)
    {
        Result<InvitationStatisticsResponse> result = await invitationService.GetInvitationStatistics(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet(AppConstants.InvitationEndpoints.GetOrganisationInvitations, Name = AppConstants.InvitationEndpoints.GetOrganisationInvitations)]
    [ApiDocumentation(AppConstants.InvitationEndpoints.GetOrganisationInvitations)]
    public async Task<IActionResult> GetOrganisationInvitations([FromQuery] GetOrganisationInvitationsRequest request)
    {
        Result<PagedResponse<OrganisationInvitationsResponse>> result = await invitationService.GetOrganisationInvitations(request);
        return result.ToActionResult(HttpContext);
    }
}