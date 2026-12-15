
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Nexora.Models.Interfaces;
using Shared.Application.Interfaces;
using System.Reflection;

namespace Shared.Application.Infrastructures.Authorization;

public sealed class AuthorizationScopeResolver : IAuthorizationScopeResolver
{
    private readonly IRepository<ApplicationRole> _roleRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly ILogger<AuthorizationScopeResolver> _logger;

    public AuthorizationScopeResolver(IServiceFactory serviceFactory)
    {
        IUnitOfWork unitOfWork = serviceFactory.GetService<IUnitOfWork>();
        _roleRepo = unitOfWork.GetRepository<ApplicationRole>();
        _userRoleRepo = unitOfWork.GetRepository<ApplicationUserRole>();
        _membershipRepo = unitOfWork.GetRepository<OrganisationMembership>();
        _logger = serviceFactory.GetService<ILogger<AuthorizationScopeResolver>>();
    }

    public async Task<AuthorizationOperationScope?> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        Endpoint? endpoint = httpContext.GetEndpoint();

        AuthorizationScopeAttribute? scopeAttribute = endpoint?.Metadata.GetMetadata<AuthorizationScopeAttribute>();

        if (scopeAttribute?.Scope != AuthorizationScope.Both)
        {
            return null;
        }

        string? endpointName = endpoint?
            .Metadata
            .GetMetadata<EndpointNameMetadata>()?
            .EndpointName?
            .Trim()
            .ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(endpointName))
        {
            return null;
        }

        ControllerActionDescriptor? actionDescriptor = endpoint?
            .Metadata
            .GetMetadata<ControllerActionDescriptor>();

        if (actionDescriptor is null)
        {
            return null;
        }

        if (!TryResolveRequestContract(actionDescriptor, out Type? requestType, out BindingSource? bindingSource))
        {
            return null;
        }

        if (requestType is null || bindingSource is null)
        {
            return null;
        }

        HttpRequest request = httpContext.Request;

        if (bindingSource == BindingSource.Query && !HttpMethods.IsGet(request.Method))
        {
            return null;
        }

        if (bindingSource == BindingSource.Body && HttpMethods.IsGet(request.Method))
        {
            return null;
        }

        if (HasStringProperty(requestType, "RoleId"))
        {
            return await ResolveRoleScopeAsync(endpointName, request, requestType, bindingSource, cancellationToken);
        }

        if (HasStringProperty(requestType, "UserId"))
        {
            return await ResolveUserScopeAsync(endpointName, request, requestType, bindingSource, cancellationToken);
        }

        return null;
    }

    private static bool TryResolveRequestContract(ControllerActionDescriptor actionDescriptor, out Type? requestType, out BindingSource? bindingSource)
    {
        requestType = null;
        bindingSource = null;

        if (actionDescriptor.Parameters.Count != 1)
        {
            return false;
        }

        ControllerParameterDescriptor? parameter = actionDescriptor.Parameters[0] as ControllerParameterDescriptor;
        if (parameter is null || !typeof(ISharedAuthorizationRequest).IsAssignableFrom(parameter.ParameterType)
            || parameter.BindingInfo?.BinderType is not null || parameter.BindingInfo?.BinderModelName is not null)
        {
            return false;
        }

        BindingSource? source = parameter.BindingInfo?.BindingSource;
        if ((source != BindingSource.Query && source != BindingSource.Body) || (source == BindingSource.Query && parameter.Name != "request"))
        {
            return false;
        }

        requestType = parameter.ParameterType;
        bindingSource = source;

        return true;
    }

    private static bool HasStringProperty(Type requestType, string propertyName)
    {
        return HasTypedProperty(requestType, propertyName, typeof(string));
    }

    private static bool HasTypedProperty(Type requestType, string propertyName, Type propertyType)
    {
        List<PropertyInfo> matches = FindScopeProperties(requestType, propertyName).Take(2).ToList();
        return matches.Count == 1 && matches[0].PropertyType == propertyType;
    }

    private static bool HasProperty(Type requestType, string propertyName) =>
        FindScopeProperties(requestType, propertyName).Any();

    private static IEnumerable<PropertyInfo> FindScopeProperties(Type requestType, string propertyName) =>
        requestType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase));

    private static async Task<Dictionary<string, string?>?> ReadRequestPropertiesAsync(HttpRequest request, BindingSource bindingSource, IReadOnlyDictionary<string, bool> properties, CancellationToken cancellationToken)
    {
        if (bindingSource == BindingSource.Query)
        {
            bool success = AuthorizationRequestReader.TryReadQueryProperties(request.Query, properties, out Dictionary<string, string?> values);

            return success ? values : null;
        }

        if (bindingSource == BindingSource.Body)
        {
            return await AuthorizationRequestReader.ReadJsonBodyAsync(request, properties, cancellationToken);
        }

        return null;
    }

    private async Task<AuthorizationOperationScope?> ResolveUserScopeAsync(string endpointName, HttpRequest request, Type requestType, BindingSource bindingSource, CancellationToken cancellationToken)
    {
        if (HasProperty(requestType, "RoleId") || HasProperty(requestType, "NewRoleId") || HasProperty(requestType, "UserIds")
            || !HasStringProperty(requestType, "OrganisationId"))
        {
            return null;
        }

        Dictionary<string, bool> properties = new(StringComparer.OrdinalIgnoreCase)
        {
            ["UserId"] = true,
            ["OrganisationId"] = false
        };

        Dictionary<string, string?>? values = await ReadRequestPropertiesAsync(request, bindingSource, properties, cancellationToken);
        if (values is null)
        {
            return null;
        }

        string? targetUserId = values["UserId"];
        string? requestedOrganisationId = values["OrganisationId"];

        if (string.IsNullOrWhiteSpace(targetUserId))
        {
            return null;
        }

        if (requestedOrganisationId is null)
        {
            _logger.LogDebug("Authorization user operation. Endpoint: {Endpoint}, TargetUserId: {TargetUserId}, Scope: {Scope}",
                endpointName, targetUserId, AuthorizationScope.Platform);

            return new AuthorizationOperationScope(AuthorizationScope.Platform, null);
        }

        if (!Guid.TryParseExact(requestedOrganisationId, "D", out Guid parsedOrganisationId))
        {
            return null;
        }

        string organisationId = parsedOrganisationId.ToString("D");

        _logger.LogDebug("Authorization user operation. Endpoint: {Endpoint}, TargetUserId: {TargetUserId}, Scope: {Scope}, TargetOrganisationId: {TargetOrganisationId}",
            endpointName, targetUserId, AuthorizationScope.Organisation, organisationId);

        return new AuthorizationOperationScope(AuthorizationScope.Organisation, organisationId);
    }

    private async Task<AuthorizationOperationScope?> ResolveRoleScopeAsync(string endpointName, HttpRequest request, Type requestType, BindingSource bindingSource, CancellationToken cancellationToken)
    {
        if (!HasStringProperty(requestType, "OrganisationId"))
        {
            return null;
        }

        bool isReplacement = HasStringProperty(requestType, "NewRoleId");

        bool hasSingleUser = HasStringProperty(requestType, "UserId");

        bool hasMultipleUsers = HasProperty(requestType, "UserIds");

        if (hasSingleUser && hasMultipleUsers || HasProperty(requestType, "UserId")
            && !hasSingleUser || hasMultipleUsers && !HasTypedProperty(requestType, "UserIds", typeof(List<string>))
            ||  HasProperty(requestType, "NewRoleId") && (!isReplacement || (!hasSingleUser && !hasMultipleUsers)))
        {
            return null;
        }

        // Role-claim operations have neither a UserId
        // nor a UserIds collection.
        bool isRoleClaims = !hasSingleUser && !hasMultipleUsers;

        Dictionary<string, bool> properties = new(StringComparer.OrdinalIgnoreCase)
        {
            ["RoleId"] = true,
            ["OrganisationId"] = false
        };

        if (isReplacement)
        {
            properties["NewRoleId"] = true;
        }

        if (isReplacement && hasSingleUser)
        {
            properties["UserId"] = false;
        }

        Dictionary<string, string?>? values = await ReadRequestPropertiesAsync(request, bindingSource, properties, cancellationToken);
        if (values is null)
        {
            return null;
        }

        string? roleId = values["RoleId"];
        string? requestedOrganisationId = values["OrganisationId"];

        string? newRoleId = isReplacement ? values["NewRoleId"] : null;

        string? replacementUserId = isReplacement && hasSingleUser ? values["UserId"] : null;

        if (string.IsNullOrWhiteSpace(roleId))
        {
            return null;
        }

        if (isReplacement && string.IsNullOrWhiteSpace(newRoleId))
        {
            return null;
        }

        List<ApplicationRole> roles = await _roleRepo.GetQueryable().Include(role => role.RoleType)
            .Where(role => role.Id == roleId || (isReplacement && role.Id == newRoleId))
                .ToListAsync(cancellationToken);

        ApplicationRole? previousRole = roles.FirstOrDefault(role => role.Id == roleId);
        if (previousRole is null)
        {
            return null;
        }

        ApplicationRole? targetRole = previousRole;

        if (isReplacement)
        {
            targetRole = roles.FirstOrDefault(role => role.Id == newRoleId);

            if (targetRole is null || previousRole.RoleTypeId != targetRole.RoleTypeId)
            {
                return null;
            }
        }

        if (targetRole is null || !targetRole.RoleType.Active || !previousRole.RoleType.Active)
        {
            return null;
        }

        if (!targetRole.Active)
        {
            // Completed inactive-role replacement retries
            // are supported only for single-user
            // replacement operations.
            if (!isReplacement || !hasSingleUser || previousRole.Id == targetRole.Id || !Guid.TryParseExact(replacementUserId, "D", out Guid userKey))
            {
                return null;
            }

            string targetUserId = userKey.ToString("D");

            bool completedReplacement;

            if (targetRole.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode && requestedOrganisationId is null
                && !string.IsNullOrWhiteSpace(previousRole.Name) && !string.IsNullOrWhiteSpace(targetRole.Name))
            {
                List<string> assignedRoleIds = await _userRoleRepo.GetQueryable()
                    .Where(userRole => userRole.UserId == targetUserId
                        && (userRole.RoleId == previousRole.Id || userRole.RoleId == targetRole.Id))
                    .Select(userRole => userRole.RoleId)
                    .ToListAsync(cancellationToken);

                completedReplacement = assignedRoleIds.Contains(targetRole.Id) && !assignedRoleIds.Contains(previousRole.Id);
            }
            else if (targetRole.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode
                && Guid.TryParseExact(requestedOrganisationId, "D", out Guid organisationKey))
            {
                string targetOrganisationId = organisationKey.ToString("D");

                completedReplacement = await _membershipRepo.GetQueryable().AnyAsync(membership => membership.UserId == targetUserId
                    && membership.OrganisationId == targetOrganisationId && membership.Active && membership.RoleId == targetRole.Id, cancellationToken);
            }
            else
            {
                return null;
            }

            if (!completedReplacement)
            {
                return null;
            }
        }

        // Role-claim operations require an active role.
        if (isRoleClaims && !previousRole.Active)
        {
            return null;
        }

        _logger.LogDebug("Authorization requested role operation. Endpoint: {Endpoint}, PreviousRoleId: {PreviousRoleId}, PreviousRoleName: {PreviousRoleName}, PreviousRoleActive: {PreviousRoleActive}, TargetRoleId: {TargetRoleId}, TargetRoleName: {TargetRoleName}, TargetRoleActive: {TargetRoleActive}, RoleType: {RoleType}, TargetOrganisationId: {TargetOrganisationId}",
            endpointName,
            previousRole.Id,
            previousRole.Name,
            previousRole.Active,
            targetRole.Id,
            targetRole.Name,
            targetRole.Active,
            targetRole.RoleType.Code,
            requestedOrganisationId);

        if (targetRole.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode)
        {
            return requestedOrganisationId is null
                ? new AuthorizationOperationScope(AuthorizationScope.Platform, null)
                : null;
        }

        if (targetRole.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode)
        {
            if (string.IsNullOrWhiteSpace(requestedOrganisationId))
            {
                return null;
            }

            if (isRoleClaims)
            {
                if (!Guid.TryParse(requestedOrganisationId, out Guid parsedOrganisationId))
                {
                    return null;
                }

                requestedOrganisationId = parsedOrganisationId.ToString("D");
            }

            return new AuthorizationOperationScope(AuthorizationScope.Organisation, requestedOrganisationId);
        }

        return null;
    }
}