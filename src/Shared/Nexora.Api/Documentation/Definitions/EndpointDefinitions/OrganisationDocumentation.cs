using Nexora.Api.Controllers;
using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class OrganisationDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            [OrganisationDocumentationKeys.GetOrganisations] = new ApiOperationDocumentation
            {
                Summary = "List organisations",
                Description = "Returns a page of organisations with all their members. Supports name search, active status, current plan and subscription status, and an inclusive yyyy-MM-dd creation date range. Organisations are ordered by newest creation date, with the ID breaking ties. Requires a Platform permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationResponse>>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                }
            },
            [OrganisationDocumentationKeys.GetOrganisationMembers] = new ApiOperationDocumentation
            {
                Summary = "List organisation members",
                Description = "Independently paginates members in the requested organisation. Supports name and email search, role, membership status and an inclusive yyyy-MM-dd membership creation date range. Members are ordered by last name, first name and membership ID. Requires a Platform or Organisation permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationMemberResponse>>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [OrganisationDocumentationKeys.GetOrganisationMember] = new ApiOperationDocumentation
            {
                Summary = "Get an organisation member",
                Description = "Returns a membership by organisation and membership ID, including inactive memberships. Requires a Platform or Organisation permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<OrganisationMemberResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                }
            },
            [OrganisationDocumentationKeys.ToggleOrganisationMemberStatus] = new ApiOperationDocumentation
            {
                Summary = "Toggle an organisation member's status",
                Description = "Reverses the membership's active status and clears its current flag on deactivation. Requires a Platform or Organisation permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The membership operation conflicts with the current state."),
                }
            },
            [OrganisationDocumentationKeys.LeaveOrganisation] = new ApiOperationDocumentation
            {
                Summary = "Leave an organisation",
                Description = "Deactivates the authenticated user's active membership in the selected organisation. The last active Owner cannot leave. Requires the leave-organisation permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The membership operation conflicts with the current state."),
                }
            },
            [OrganisationDocumentationKeys.GetOrganisationStatistics] = new ApiOperationDocumentation
            {
                Summary = "Get organisation statistics",
                Description = "Returns organisation and membership totals and daily, monthly and yearly registration counts based on UTC dates. Requires a Platform permission.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<OrganisationStatisticsResponse>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                }
            },
            [OrganisationController.CreateOrganisationEndpoint] = new ApiOperationDocumentation
            {
                Summary = "Register an organisation",
                Description = "Creates the organisation, its representative’s account, the initial Owner membership, a current FREE subscription and zeroed QR usage in one transaction.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "The organisation ID.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("An account already uses the email address or the required FREE subscription reference data is unavailable.")
                }
            },
            [OrganisationDocumentationKeys.UpdateOrganisation] = new ApiOperationDocumentation
            {
                Summary = "Update organisation information",
                Description = "Updates the name and description of the selected organisation.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The updated organisation ID.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound()
                }
            },
            [OrganisationDocumentationKeys.ToggleOrganisationStatus] = new ApiOperationDocumentation
            {
                Summary = "Toggle organisation status",
                Description = "Reverses the active state of the existing organisation record.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The organisation ID.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("A concurrent write conflicted with the status toggle.")
                }
            },
            [OrganisationDocumentationKeys.GetOrganisation] = new ApiOperationDocumentation
            {
                Summary = "Get organisation details",
                Description = "Returns an authorised organisation with its memberships, current subscription and QR usage.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "Organisation details.", ResponseType = typeof(SuccessResponse<OrganisationDetailsResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound()
                }
            },
            [OrganisationDocumentationKeys.GetMyOrganisations] = new ApiOperationDocumentation
            {
                Summary = "Get my organisations",
                Description = "Returns the authenticated customer's active organisations, memberships and assigned roles, including the currently selected organisation.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The customer's organisations.", ResponseType = typeof(SuccessResponse<List<UserOrganisationResponse>>) },
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden()
                }
            },
            [OrganisationDocumentationKeys.GetUserOrganisations] = new ApiOperationDocumentation
            {
                Summary = "Get user organisations",
                Description = "Returns the specified customer's active organisations, memberships and assigned roles, including the currently selected organisation. Requires platform authorization.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The specified customer's organisations.", ResponseType = typeof(SuccessResponse<List<UserOrganisationResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden()
                }
            },
            [OrganisationDocumentationKeys.SelectOrganisation] = new ApiOperationDocumentation
            {
                Summary = "Select an organisation",
                Description = "Sets the specified organisation as the authenticated customer's current organisation and returns an updated authentication response containing the JWT, assigned role and menu items.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The updated authentication response.", ResponseType = typeof(SuccessResponse<LoggedInUserResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden()
                }
            }
        };
}
