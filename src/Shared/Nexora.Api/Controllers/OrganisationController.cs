using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Documentation.Definitions.EndpointDefinitions;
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
[Route("api/organisation")]
public sealed class OrganisationController(IOrganisationService organisationService) : BaseController
{
    public const string CreateOrganisationEndpoint = "create-organisation";

    [AllowAnonymous]
    [HttpPost(CreateOrganisationEndpoint, Name = CreateOrganisationEndpoint)]
    [ApiDocumentation(CreateOrganisationEndpoint)]
    public async Task<IActionResult> CreateOrganisation([FromBody] CreateOrganisationRequest request)
    {
        Result<string> result = await organisationService.CreateOrganisation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Organisation)]
    [HttpPatch("update-organisation", Name = "update-organisation")]
    [ApiDocumentation(OrganisationDocumentationKeys.UpdateOrganisation)]
    public async Task<IActionResult> UpdateOrganisation([FromBody] UpdateOrganisationRequest request)
    {
        Result<string> result = await organisationService.UpdateOrganisation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpPatch("toggle-organisation-status", Name = "toggle-organisation-status")]
    [ApiDocumentation(OrganisationDocumentationKeys.ToggleOrganisationStatus)]
    public async Task<IActionResult> ToggleOrganisationStatus([FromBody] ToggleOrganisationStatusRequest request)
    {
        Result<string> result = await organisationService.ToggleOrganisationStatus(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Both)]
    [HttpGet("get-organisation", Name = "get-organisation")]
    [ApiDocumentation(OrganisationDocumentationKeys.GetOrganisation)]
    public async Task<IActionResult> GetOrganisation([FromQuery] GetOrganisationRequest request)
    {
        Result<OrganisationDetailsResponse> result = await organisationService.GetOrganisation(request);
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpGet("get-my-organisations", Name = "get-my-organisations")]
    [ApiDocumentation(OrganisationDocumentationKeys.GetMyOrganisations)]
    public async Task<IActionResult> GetMyOrganisations()
    {
        Result<List<UserOrganisationResponse>> result = await organisationService.GetUserOrganisations();
        return result.ToActionResult(HttpContext);
    }

    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-user-organisations", Name = "get-user-organisations")]
    [ApiDocumentation(OrganisationDocumentationKeys.GetUserOrganisations)]
    public async Task<IActionResult> GetUserOrganisations([FromQuery] GetUserOrganisationsRequest request)
    {
        Result<List<UserOrganisationResponse>> result = await organisationService.GetUserOrganisations(request.UserId);
        return result.ToActionResult(HttpContext);
    }

    [Authorize]
    [HttpPatch("select-organisation", Name = "select-organisation")]
    [ApiDocumentation(OrganisationDocumentationKeys.SelectOrganisation)]
    public async Task<IActionResult> SelectOrganisation([FromBody] GetOrganisationRequest request)
    {
        Result<LoggedInUserResponse> result = await organisationService.SelectOrganisation(request);
        return result.ToActionResult(HttpContext);
    }
}
