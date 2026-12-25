using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions;

public static class AuthenticationDocumentation
{
    public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
        new Dictionary<string, ApiOperationDocumentation>
        {
            ["login"] = Describe<LoggedInUserResponse>("Sign in", "Verifies the password, records the authentication outcome and issues an access token and a refresh cookie.", true, true),
            ["refresh-token"] = Describe<JwtTokenResponse>("Refresh the access token", "Rotates the refresh cookie and issues a new access token.", true, true),
            ["logout"] = Describe<string>("Log out", "Revokes the refresh token for the current session and clears the refresh cookie.", true),
            ["logout-all"] = Describe<string>("Log out of all sessions", "Revokes all refresh tokens for the authenticated account.", true),
            ["verify-user"] = Describe<string>("Verify the account", "Confirms the email and sets a password using the tokens from the verification link.", notFound: true),
            ["request-password-reset"] = Describe<string>("Request a password reset email", "Queues a reset request and returns the same response for every valid email address."),
            ["reset-password"] = Describe<string>("Reset the password", "Verifies the Identity reset token and sets the new password."),
            ["change-password"] = Describe<string>("Change the password", "Updates the authenticated account's password through Identity.", true, true, true),
            ["update-recovery-email"] = Describe<string>("Update the recovery email", "Saves the recovery email for the authenticated account.", true, true, true),
            ["request-change-email"] = Describe<string>("Request a change-email link", "Queues a change-email link for delivery to the authenticated account's stored recovery address.", true),
            ["change-email"] = Describe<string>("Change the email", "Verifies the email-change token and updates the email and username together.", true, true, true),
            [AuditTrailDocumentationKeys.GetAuditTrails] = Describe<PagedResponse<AuditTrailResponse>>("Read audit trails", "Returns a filtered page of audit events and recorded locations.", true, true)
        };

    private static ApiOperationDocumentation Describe<T>(string summary, string description, bool unauthorized = false, bool forbidden = false, bool notFound = false)
    {
        Dictionary<string, ApiResponseDocumentation> responses = new()
        {
            ["200"] = new ApiResponseDocumentation { Description = "The operation succeeded.", ResponseType = typeof(SuccessResponse<T>) },
            ["400"] = CommonApiResponses.BadRequest()
        };

        if (unauthorized)
        {
            responses["401"] = CommonApiResponses.Unauthorized();
        }

        if (forbidden)
        {
            responses["403"] = CommonApiResponses.Forbidden();
        }

        if (notFound)
        {
            responses["404"] = CommonApiResponses.NotFound();
        }

        return new ApiOperationDocumentation { Summary = summary, Description = description, Responses = responses };
    }
}