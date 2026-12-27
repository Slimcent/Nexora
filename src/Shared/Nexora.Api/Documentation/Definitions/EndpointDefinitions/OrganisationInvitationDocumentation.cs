using Nexora.Api.Documentation.Models;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class OrganisationInvitationDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            [AppConstants.InvitationEndpoints.CreateInvitation] = new ApiOperationDocumentation
            {
                Summary = "Create an invitation",
                Description = "Creates an invitation and queues delivery after commit.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.CreateInvitations] = new ApiOperationDocumentation
            {
                Summary = "Create invitations in bulk",
                Description = "Creates the submitted invitations atomically and queues delivery after commit.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["201"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<int>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetInvitation] = new ApiOperationDocumentation
            {
                Summary = "Get an invitation",
                Description = "Retrieves an invitation by ID using its persisted organisation.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<OrganisationInvitationResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetInvitations] = new ApiOperationDocumentation
            {
                Summary = "List invitations",
                Description = "Pages invitations for an organisation. Date filters use dd-MM-yyyy.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationInvitationResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetMyInvitations] = new ApiOperationDocumentation
            {
                Summary = "List my invitations",
                Description = "Lists invitations for the authenticated Customer. Omit UserId.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationInvitationResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetUserInvitations] = new ApiOperationDocumentation
            {
                Summary = "List invitations for a user",
                Description = "Requires a Platform permission and the target user ID.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationInvitationResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.ValidateInvitation] = new ApiOperationDocumentation
            {
                Summary = "Validate an invitation",
                Description = "Checks the invitation and recipient eligibility using the invitation token.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<ValidateInvitationResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.AcceptInvitation] = new ApiOperationDocumentation
            {
                Summary = "Accept an invitation",
                Description = "Accepts a valid invitation. Required fields depend on whether the recipient already has an account and is signed in.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.DeclineInvitation] = new ApiOperationDocumentation
            {
                Summary = "Decline an invitation",
                Description = "Declines a valid pending invitation using its token.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.RevokeInvitation] = new ApiOperationDocumentation
            {
                Summary = "Revoke an invitation",
                Description = "Revokes a pending invitation using its persisted organisation.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.ResendInvitation] = new ApiOperationDocumentation
            {
                Summary = "Resend an invitation",
                Description = "Renews the invitation token and queues delivery after commit.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<string>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetInvitationStatistics] = new ApiOperationDocumentation
            {
                Summary = "Get invitation statistics",
                Description = "Returns status totals for an organisation. Date filters use dd-MM-yyyy.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<InvitationStatisticsResponse>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
            [AppConstants.InvitationEndpoints.GetOrganisationInvitations] = new ApiOperationDocumentation
            {
                Summary = "List organisations with invitations",
                Description = "Requires a Platform permission. Pages organisations and returns a preview of up to ten matching invitations per organisation.",
                Responses = new Dictionary<string, ApiResponseDocumentation>
                {
                    ["200"] = new ApiResponseDocumentation { Description = "The operation result.", ResponseType = typeof(SuccessResponse<PagedResponse<OrganisationInvitationsResponse>>) },
                    ["400"] = CommonApiResponses.BadRequest(),
                    ["401"] = CommonApiResponses.Unauthorized(),
                    ["403"] = CommonApiResponses.Forbidden(),
                    ["404"] = CommonApiResponses.NotFound(),
                    ["409"] = CommonApiResponses.Conflict("The invitation operation conflicts with the current state.")
                }
            },
        };
}