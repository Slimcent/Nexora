using Nexora.Api.Documentation.Definitions.Keys;
using Nexora.Api.Documentation.Models;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Results;

namespace Nexora.Api.Documentation.Definitions.EndpointDefinitions
{
    public static class PermissionDocumentation
    {
        public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations =
            new Dictionary<string, ApiOperationDocumentation>
            {
                [PermissionDocumentationKeys.GetPermissions] = new ApiOperationDocumentation
                {
                    Summary = "Get Permissions",
                    Description = "Returns the permission catalogue with optional role type and active filters.",
                    Responses = new Dictionary<string, ApiResponseDocumentation>
                    {
                        ["200"] = new ApiResponseDocumentation
                        {
                            Description = "The operation completed successfully.",
                            ResponseType = typeof(SuccessResponse<List<PermissionResponse>>)
                        },
                        ["400"] = CommonApiResponses.BadRequest(),
                        ["404"] = CommonApiResponses.NotFound(),
                    }
                },
            };
    }
}