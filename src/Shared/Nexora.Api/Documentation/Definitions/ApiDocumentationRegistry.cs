using Nexora.Api.Documentation.Definitions.EndpointDefinitions;
using Nexora.Api.Documentation.Models;

namespace Nexora.Api.Documentation.Definitions
{
    public static class ApiDocumentationRegistry
    {
        public static readonly IReadOnlyDictionary<string, ApiOperationDocumentation> Operations = BuildOperations();

        private static IReadOnlyDictionary<string, ApiOperationDocumentation> BuildOperations()
        {
            Dictionary<string, ApiOperationDocumentation> operations = new();

            AddOperations(operations, RoleDocumentation.Operations);
            AddOperations(operations, ClaimsDocumentation.Operations);
            AddOperations(operations, PermissionDocumentation.Operations);

            AddOperations(operations, MenuDocumentation.Operations);

            AddOperations(operations, StaffDocumentation.Operations);
            AddOperations(operations, UserDocumentation.Operations);
            AddOperations(operations, OrganisationDocumentation.Operations);
            AddOperations(operations, OrganisationInvitationDocumentation.Operations);

            AddOperations(operations, AuthenticationDocumentation.Operations);

            return operations;
        }

        private static void AddOperations(IDictionary<string, ApiOperationDocumentation> target, IReadOnlyDictionary<string, ApiOperationDocumentation> source)
        {
            foreach (KeyValuePair<string, ApiOperationDocumentation> operation in source)
            {
                target.Add(operation.Key, operation.Value);
            }
        }
    }
}