
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Nexora.Models.Extensions;
using Shared.Application.Interfaces;
using System.Text.Json;

namespace Shared.Application.Infrastructures.Authorization;

public class CustomAuthorizationHandler : AuthorizationHandler<AuthorizationRequirement>
{
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly IRepository<ApplicationUser> _userRepo;
    private readonly IRepository<ApplicationRole> _roleRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IRepository<ApplicationUserClaim> _userClaimRepo;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly IRepository<OrganisationRoleClaim> _organisationRolePermissionRepo;
    private readonly IRepository<OrganisationUserClaim> _organisationUserPermissionRepo;
    private readonly IRepository<UserClaimBlacklist> _blacklistRepo;
    private readonly ILogger<CustomAuthorizationHandler> _logger;

    public CustomAuthorizationHandler(IServiceFactory serviceFactory)
    {
        IUnitOfWork unitOfWork = serviceFactory.GetService<IUnitOfWork>();

        _userRepo = unitOfWork.GetRepository<ApplicationUser>();
        _userRoleRepo = unitOfWork.GetRepository<ApplicationUserRole>();
        _userClaimRepo = unitOfWork.GetRepository<ApplicationUserClaim>();
        _membershipRepo = unitOfWork.GetRepository<OrganisationMembership>();
        _organisationRolePermissionRepo = unitOfWork.GetRepository<OrganisationRoleClaim>();
        _organisationUserPermissionRepo = unitOfWork.GetRepository<OrganisationUserClaim>();
        _blacklistRepo = unitOfWork.GetRepository<UserClaimBlacklist>();
        _roleRepo = unitOfWork.GetRepository<ApplicationRole>();
        _contextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
        _logger = serviceFactory.GetService<ILogger<CustomAuthorizationHandler>>();
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AuthorizationRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        string? userId = context.User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
        {
            context.Fail();
            return;
        }

        Endpoint? endpoint = _contextAccessor.HttpContext?.GetEndpoint();

        string? routeClaim = endpoint?
            .Metadata
            .GetMetadata<EndpointNameMetadata>()?
            .EndpointName?
            .Trim()
            .ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(routeClaim))
        {
            context.Fail();
            return;
        }

        CancellationToken cancellationToken = _contextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;

        bool userActive = await _userRepo.GetQueryable().AnyAsync(user => user.Id == userId && user.Active, cancellationToken);

        if (!userActive)
        {
            context.Fail();
            return;
        }

        // Platform role claims.
        List<ApplicationUserRole> userRoles = await _userRoleRepo.GetQueryable()
            .Include(userRole => userRole.Role).ThenInclude(role => role.RoleType)
            .Include(userRole => userRole.Role).ThenInclude(role => role.RoleClaims)
            .Where(userRole => userRole.UserId == userId)
            .ToListAsync(cancellationToken);

        foreach (ApplicationUserRole userRole in userRoles)
        {
            _logger.LogDebug("Authorization caller role. UserId: {UserId}, RoleId: {RoleId}, RoleName: {RoleName}, RoleType: {RoleType}, AssignmentActive: {AssignmentActive}",
                userId,
                userRole.RoleId,
                userRole.Role.Name,
                userRole.Role.RoleType.Code,
                userRole.Active);
        }

        bool userRoleHasClaim = userRoles.Any(userRole => userRole.Active && userRole.Role.Active && userRole.Role.RoleType.Active
            && userRole.Role.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode
            && userRole.Role.RoleClaims.Any(roleClaim => roleClaim.Active
            && roleClaim.ClaimType == SeedingConstants.Administration.ClaimType
            && roleClaim.ClaimValue != null
            && roleClaim.ClaimValue.Trim().ToLowerInvariant() == routeClaim));

        // Direct Platform user claims.
        IEnumerable<ApplicationUserClaim> userClaims = await _userClaimRepo.GetByAsync(userClaim => userClaim.UserId == userId);

        bool userClaimHasClaim = userClaims.Any(userClaim => userClaim.Active
            && userClaim.ClaimType == SeedingConstants.Administration.ClaimType && userClaim.ClaimValue != null
            && userClaim.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

        bool platformHasClaim = userRoleHasClaim || userClaimHasClaim;

        // Organisation role and direct user claims.
        bool organisationRoleHasClaim = false;
        bool organisationUserHasClaim = false;

        List<System.Security.Claims.Claim> organisationClaims = context.User.FindAll("organisation_id").ToList();

        if (organisationClaims.Count > 1)
        {
            context.Fail();
            return;
        }

        string? organisationId = organisationClaims.FirstOrDefault()?.Value;

        if (!string.IsNullOrWhiteSpace(organisationId))
        {
            OrganisationMembership? membership = await _membershipRepo.GetQueryable().Include(membership => membership.Organisation)
                .Include(membership => membership.Role).ThenInclude(role => role.RoleType)
                .FirstOrDefaultAsync(membership => membership.UserId == userId && membership.OrganisationId == organisationId
                    && membership.Active && membership.Organisation.Active && membership.Role.Active
                    && membership.Role.RoleType.Active
                    && membership.Role.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode, cancellationToken);

            if (membership is not null)
            {
                _logger.LogDebug("Authorization caller Organisation role. UserId: {UserId}, RoleId: {RoleId}, RoleName: {RoleName}, RoleType: {RoleType}, OrganisationId: {OrganisationId}, Endpoint: {Endpoint}",
                    userId,
                    membership.RoleId,
                    membership.Role.Name,
                    membership.Role.RoleType.Code,
                    membership.OrganisationId,
                    routeClaim);

                List<OrganisationRoleClaim> roleClaims = await _organisationRolePermissionRepo.GetQueryable()
                    .Include(roleClaim => roleClaim.Permission).ThenInclude(permission => permission.RoleType)
                    .Where(roleClaim => roleClaim.OrganisationId == membership.OrganisationId
                        && roleClaim.RoleId == membership.RoleId)
                    .ToListAsync(cancellationToken);

                List<OrganisationUserClaim> userOrganisationClaims = await _organisationUserPermissionRepo.GetQueryable()
                    .Include(userClaim => userClaim.Permission).ThenInclude(permission => permission.RoleType)
                    .Where(userClaim => userClaim.OrganisationMembershipId == membership.Id)
                    .ToListAsync(cancellationToken);

                organisationRoleHasClaim = roleClaims.Any(roleClaim => roleClaim.Active && roleClaim.Permission.Active
                    && roleClaim.Permission.RoleType.Active
                    && roleClaim.Permission.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode
                    && roleClaim.Permission.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

                organisationUserHasClaim = userOrganisationClaims.Any(userClaim => userClaim.Active && userClaim.Permission.Active
                    && userClaim.Permission.RoleType.Active && userClaim.Permission.RoleType.Code == SeedingConstants.RoleTypes.OrganisationCode
                    && userClaim.Permission.ClaimValue.Trim().ToLowerInvariant() == routeClaim);
            }
        }

        bool organisationHasClaim = organisationRoleHasClaim || organisationUserHasClaim;

        // A blacklisted claim denies access regardless of its role, user claim or menu.
        bool isBlacklisted = await _blacklistRepo.GetQueryable().AnyAsync(blacklist => blacklist.UserId == userId
            && blacklist.Active && blacklist.Claim.Trim().ToLower() == routeClaim
            && (blacklist.OrganisationId == null || (organisationId != null && blacklist.OrganisationId == organisationId)),
                cancellationToken);

        AuthorizationScopeAttribute? scopeAttribute = endpoint?
            .Metadata
            .GetMetadata<AuthorizationScopeAttribute>();

        if (scopeAttribute is null)
        {
            _logger.LogWarning("Authorization denied for user {UserId}. Endpoint {RouteClaim} has no authorization scope.",
                userId,
                routeClaim);

            context.Fail();
            return;
        }

        AuthorizationScope scope = scopeAttribute.Scope;

        string? requestedOrganisationId = null;

        if (scope == AuthorizationScope.Both)
        {
            HttpRequest? request = _contextAccessor.HttpContext?.Request;

            if (request is null)
            {
                context.Fail();
                return;
            }

            (AuthorizationScope Scope, string? OrganisationId)? operation =
                await ResolveSharedOperationScopeAsync(
                    routeClaim,
                    request,
                    cancellationToken);

            if (operation is null)
            {
                _logger.LogWarning("Authorization denied. UserId: {UserId}, Endpoint: {Endpoint}, Reason: {Reason}",
                    userId,
                    routeClaim,
                    "SharedOperationScopeUnresolved");

                context.Fail();
                return;
            }

            scope = operation.Value.Scope;
            requestedOrganisationId = operation.Value.OrganisationId;
        }

        // Compare the requested Organisation with the selected Organisation.
        bool sameOrganisation =
            scopeAttribute.Scope == AuthorizationScope.Organisation ||
            (scope == AuthorizationScope.Organisation &&
             !string.IsNullOrWhiteSpace(requestedOrganisationId) &&
             string.Equals(
                 requestedOrganisationId,
                 organisationId,
                 StringComparison.Ordinal));

        bool hasClaim = scope switch
        {
            AuthorizationScope.Platform =>
                platformHasClaim,

            AuthorizationScope.Organisation =>
                organisationHasClaim && sameOrganisation,

            _ => false
        };

        hasClaim = hasClaim && !isBlacklisted;

        _logger.LogInformation(
            "Authorization evaluated. UserId: {UserId}, Endpoint: {Endpoint}, HttpMethod: {HttpMethod}, Scope: {Scope}, SelectedOrganisationId: {SelectedOrganisationId}, TargetOrganisationId: {TargetOrganisationId}, PlatformRoleGrant: {PlatformRoleGrant}, PlatformUserGrant: {PlatformUserGrant}, OrganisationRoleGrant: {OrganisationRoleGrant}, OrganisationUserGrant: {OrganisationUserGrant}, Blacklisted: {Blacklisted}, Allowed: {Allowed}",
            userId,
            routeClaim,
            _contextAccessor.HttpContext?.Request.Method,
            scope,
            organisationId,
            requestedOrganisationId,
            userRoleHasClaim,
            userClaimHasClaim,
            organisationRoleHasClaim,
            organisationUserHasClaim,
            isBlacklisted,
            hasClaim);

        if (hasClaim)
        {
            _logger.LogInformation("Authorization succeeded for user {UserId}. Required claim: {RouteClaim}",
                userId,
                routeClaim);

            context.Succeed(requirement);
            return;
        }

        _logger.LogWarning("Authorization denied for user {UserId}. Required claim: {RouteClaim}",
            userId,
            routeClaim);

        context.Fail();
    }


    private async Task<(AuthorizationScope Scope, string? OrganisationId)?>
        ResolveSharedOperationScopeAsync(
            string routeClaim,
            HttpRequest request,
            CancellationToken cancellationToken)
    {
        bool isUserClaims = routeClaim is
            "get-user-claims" or
            "get-all-user-claims" or
            "replace-user-claims" or
            "add-user-claims";

        if (isUserClaims)
        {
            return await ResolveUserClaimScopeAsync(
                routeClaim,
                request,
                cancellationToken);
        }

        bool isAssignment = routeClaim is
            "add-user-to-role" or
            "add-users-to-role";

        bool isReplacement = routeClaim is
            "remove-user-from-role" or
            "remove-users-from-role";

        bool isRoleClaims = routeClaim is
            "get-role-claims" or
            "update-role-claims";

        if (!isAssignment && !isReplacement && !isRoleClaims)
        {
            return null;
        }

        string? roleId;
        string? newRoleId = null;
        string? requestedOrganisationId;
        string? replacementUserId = null;

        if (routeClaim == "get-role-claims")
        {
            if (!TryReadQueryScope(
                    request.Query,
                    out roleId,
                    out requestedOrganisationId))
            {
                return null;
            }
        }
        else
        {
            const int maximumRequestSize = 16 * 1024;

            if (request.ContentLength > maximumRequestSize ||
                request.ContentType?.StartsWith(
                    "application/json",
                    StringComparison.OrdinalIgnoreCase) != true)
            {
                return null;
            }

            request.EnableBuffering(
                bufferThreshold: 4096,
                bufferLimit: maximumRequestSize);

            try
            {
                using JsonDocument document = await JsonDocument.ParseAsync(
                    request.Body,
                    new JsonDocumentOptions { MaxDepth = 8 },
                    cancellationToken);

                JsonElement root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                if (!TryReadScopeProperty(
                        root, "RoleId", true, out roleId) ||
                    !TryReadScopeProperty(
                        root, "OrganisationId", false,
                        out requestedOrganisationId))
                {
                    return null;
                }

                if (isReplacement &&
                    !TryReadScopeProperty(
                        root, "NewRoleId", true, out newRoleId))
                {
                    return null;
                }

                // New correction: capture the target user for
                // completed inactive-role replacement validation.
                if (routeClaim == "remove-user-from-role" &&
                    TryReadScopeProperty(
                        root, "UserId", true, out string? userId))
                {
                    replacementUserId = userId;
                }
            }
            catch (JsonException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (InvalidDataException)
            {
                return null;
            }
            finally
            {
                if (request.Body.CanSeek)
                {
                    request.Body.Position = 0;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(roleId))
        {
            return null;
        }

        if (isReplacement &&
            string.IsNullOrWhiteSpace(newRoleId))
        {
            return null;
        }

        List<ApplicationRole> roles = await _roleRepo.GetQueryable()
            .Include(role => role.RoleType)
            .Where(role =>
                role.Id == roleId ||
                (isReplacement && role.Id == newRoleId))
            .ToListAsync(cancellationToken);

        ApplicationRole? previousRole =
            roles.FirstOrDefault(role => role.Id == roleId);

        if (previousRole is null)
        {
            return null;
        }

        ApplicationRole? targetRole = previousRole;

        if (isReplacement)
        {
            targetRole = roles.FirstOrDefault(
                role => role.Id == newRoleId);

            if (targetRole is null ||
                previousRole.RoleTypeId != targetRole.RoleTypeId)
            {
                return null;
            }
        }

        if (targetRole is null ||
            !targetRole.RoleType.Active ||
            !previousRole.RoleType.Active)
        {
            return null;
        }

        if (!targetRole.Active)
        {
            if (routeClaim != "remove-user-from-role" ||
                previousRole.Id == targetRole.Id ||
                !Guid.TryParseExact(replacementUserId, "D", out Guid userKey))
            {
                return null;
            }

            string targetUserId = userKey.ToString("D");

            bool completedReplacement;

            if (targetRole.RoleType.Code ==
                    SeedingConstants.RoleTypes.PlatformCode &&
                requestedOrganisationId is null &&
                !string.IsNullOrWhiteSpace(previousRole.Name) &&
                !string.IsNullOrWhiteSpace(targetRole.Name))
            {
                List<string> assignedRoleIds = await _userRoleRepo.GetQueryable()
                    .Where(userRole =>
                        userRole.UserId == targetUserId &&
                        (userRole.RoleId == previousRole.Id ||
                         userRole.RoleId == targetRole.Id))
                    .Select(userRole => userRole.RoleId)
                    .ToListAsync(cancellationToken);

                completedReplacement =
                    assignedRoleIds.Contains(targetRole.Id) &&
                    !assignedRoleIds.Contains(previousRole.Id);
            }
            else if (targetRole.RoleType.Code ==
                         SeedingConstants.RoleTypes.OrganisationCode &&
                     Guid.TryParseExact(
                         requestedOrganisationId,
                         "D",
                         out Guid organisationKey))
            {
                string targetOrganisationId =
                    organisationKey.ToString("D");

                completedReplacement = await _membershipRepo.GetQueryable()
                    .AnyAsync(membership =>
                        membership.UserId == targetUserId &&
                        membership.OrganisationId == targetOrganisationId &&
                        membership.Active &&
                        membership.RoleId == targetRole.Id,
                        cancellationToken);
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

        _logger.LogDebug(
            "Authorization requested role operation. Endpoint: {Endpoint}, PreviousRoleId: {PreviousRoleId}, PreviousRoleName: {PreviousRoleName}, PreviousRoleActive: {PreviousRoleActive}, TargetRoleId: {TargetRoleId}, TargetRoleName: {TargetRoleName}, TargetRoleActive: {TargetRoleActive}, RoleType: {RoleType}, TargetOrganisationId: {TargetOrganisationId}",
            routeClaim,
            previousRole.Id,
            previousRole.Name,
            previousRole.Active,
            targetRole.Id,
            targetRole.Name,
            targetRole.Active,
            targetRole.RoleType.Code,
            requestedOrganisationId);

        if (targetRole.RoleType.Code ==
            SeedingConstants.RoleTypes.PlatformCode)
        {
            return requestedOrganisationId is null
                ? (AuthorizationScope.Platform, null)
                : null;
        }

        if (targetRole.RoleType.Code ==
            SeedingConstants.RoleTypes.OrganisationCode)
        {
            if (string.IsNullOrWhiteSpace(requestedOrganisationId))
            {
                return null;
            }

            if (isRoleClaims)
            {
                if (!Guid.TryParse(
                        requestedOrganisationId,
                        out Guid parsedOrganisationId))
                {
                    return null;
                }

                requestedOrganisationId =
                    parsedOrganisationId.ToString("D");
            }

            return (
                AuthorizationScope.Organisation,
                requestedOrganisationId);
        }

        return null;
    }

    private static bool TryReadQueryScope(
        IQueryCollection query,
        out string? roleId,
        out string? organisationId)
    {
        roleId = null;
        organisationId = null;

        bool roleFound = false;
        bool organisationFound = false;
        bool? usesPrefix = null;

        foreach (KeyValuePair<string,
            Microsoft.Extensions.Primitives.StringValues> parameter in query)
        {
            string key = parameter.Key;
            bool prefixed = false;

            if (key.StartsWith(
                    "request.",
                    StringComparison.OrdinalIgnoreCase))
            {
                prefixed = true;
                key = key["request.".Length..];
            }

            bool isRoleId = string.Equals(
                key,
                "RoleId",
                StringComparison.OrdinalIgnoreCase);

            bool isOrganisationId = string.Equals(
                key,
                "OrganisationId",
                StringComparison.OrdinalIgnoreCase);

            if (!isRoleId && !isOrganisationId)
            {
                continue;
            }

            if (usesPrefix.HasValue &&
                usesPrefix.Value != prefixed)
            {
                return false;
            }

            usesPrefix = prefixed;

            if (parameter.Value.Count != 1)
            {
                return false;
            }

            string? value = parameter.Value[0];

            if (isRoleId)
            {
                if (roleFound ||
                    string.IsNullOrWhiteSpace(value))
                {
                    return false;
                }

                roleFound = true;
                roleId = value;
            }
            else
            {
                if (organisationFound)
                {
                    return false;
                }

                organisationFound = true;
                organisationId = value;
            }
        }

        return roleFound;
    }

    private static bool TryReadScopeProperty(
        JsonElement root,
        string propertyName,
        bool required,
        out string? value)
    {
        value = null;
        bool found = false;

        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!string.Equals(
                    property.Name,
                    propertyName,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (found)
            {
                return false;
            }

            found = true;

            if (property.Value.ValueKind == JsonValueKind.String)
            {
                value = property.Value.GetString();
            }
            else if (!required &&
                     property.Value.ValueKind == JsonValueKind.Null)
            {
                value = null;
            }
            else
            {
                return false;
            }
        }

        return required
            ? found && !string.IsNullOrWhiteSpace(value)
            : true;
    }


    private async Task<(AuthorizationScope Scope, string? OrganisationId)?>
        ResolveUserClaimScopeAsync(
            string routeClaim,
            HttpRequest request,
            CancellationToken cancellationToken)
    {
        string? targetUserId;
        string? requestedOrganisationId;

        bool isQueryRequest = routeClaim is
            "get-user-claims" or
            "get-all-user-claims";

        if (isQueryRequest)
        {
            if (!TryReadUserQueryScope(
                    request.Query,
                    out targetUserId,
                    out requestedOrganisationId))
            {
                return null;
            }
        }
        else
        {
            const int maximumRequestSize = 16 * 1024;

            if (request.ContentLength > maximumRequestSize ||
                request.ContentType?.StartsWith(
                    "application/json",
                    StringComparison.OrdinalIgnoreCase) != true)
            {
                return null;
            }

            request.EnableBuffering(
                bufferThreshold: 4096,
                bufferLimit: maximumRequestSize);

            try
            {
                using JsonDocument document =
                    await JsonDocument.ParseAsync(
                        request.Body,
                        new JsonDocumentOptions { MaxDepth = 8 },
                        cancellationToken);

                JsonElement root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                if (!TryReadScopeProperty(
                        root,
                        "UserId",
                        true,
                        out targetUserId) ||
                    !TryReadScopeProperty(
                        root,
                        "OrganisationId",
                        false,
                        out requestedOrganisationId))
                {
                    return null;
                }
            }
            catch (JsonException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (InvalidDataException)
            {
                return null;
            }
            finally
            {
                if (request.Body.CanSeek)
                {
                    request.Body.Position = 0;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(targetUserId))
        {
            return null;
        }

        if (requestedOrganisationId is null)
        {
            _logger.LogDebug(
                "Authorization user-claim operation. Endpoint: {Endpoint}, TargetUserId: {TargetUserId}, Scope: {Scope}",
                routeClaim,
                targetUserId,
                AuthorizationScope.Platform);

            return (AuthorizationScope.Platform, null);
        }

        if (!Guid.TryParseExact(
                requestedOrganisationId,
                "D",
                out Guid parsedOrganisationId))
        {
            return null;
        }

        string organisationId =
            parsedOrganisationId.ToString("D");

        _logger.LogDebug(
            "Authorization user-claim operation. Endpoint: {Endpoint}, TargetUserId: {TargetUserId}, Scope: {Scope}, TargetOrganisationId: {TargetOrganisationId}",
            routeClaim,
            targetUserId,
            AuthorizationScope.Organisation,
            organisationId);

        return (
            AuthorizationScope.Organisation,
            organisationId);
    }


    private static bool TryReadUserQueryScope(
        IQueryCollection query,
        out string? userId,
        out string? organisationId)
    {
        userId = null;
        organisationId = null;

        bool userFound = false;
        bool organisationFound = false;
        bool? usesPrefix = null;

        foreach (KeyValuePair<string,
            Microsoft.Extensions.Primitives.StringValues> parameter in query)
        {
            string key = parameter.Key;
            bool prefixed = false;

            if (key.StartsWith(
                    "request.",
                    StringComparison.OrdinalIgnoreCase))
            {
                prefixed = true;
                key = key["request.".Length..];
            }

            bool isUserId = string.Equals(
                key,
                "UserId",
                StringComparison.OrdinalIgnoreCase);

            bool isOrganisationId = string.Equals(
                key,
                "OrganisationId",
                StringComparison.OrdinalIgnoreCase);

            if (!isUserId && !isOrganisationId)
            {
                continue;
            }

            if (usesPrefix.HasValue &&
                usesPrefix.Value != prefixed)
            {
                return false;
            }

            usesPrefix = prefixed;

            if (parameter.Value.Count != 1)
            {
                return false;
            }

            string? value = parameter.Value[0];

            if (isUserId)
            {
                if (userFound ||
                    string.IsNullOrWhiteSpace(value))
                {
                    return false;
                }

                userFound = true;
                userId = value;
            }
            else
            {
                if (organisationFound)
                {
                    return false;
                }

                organisationFound = true;
                organisationId = value;
            }
        }

        return userFound;
    }

}
