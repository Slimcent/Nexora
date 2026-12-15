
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

namespace Shared.Application.Infrastructures.Authorization;

public class CustomAuthorizationHandler : AuthorizationHandler<AuthorizationRequirement>
{
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly IRepository<ApplicationUser> _userRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IRepository<ApplicationUserClaim> _userClaimRepo;
    private readonly IRepository<OrganisationMembership> _membershipRepo;
    private readonly IRepository<OrganisationRoleClaim> _organisationRolePermissionRepo;
    private readonly IRepository<OrganisationUserClaim> _organisationUserPermissionRepo;
    private readonly IRepository<UserClaimBlacklist> _blacklistRepo;
    private readonly ILogger<CustomAuthorizationHandler> _logger;
    private readonly IAuthorizationScopeResolver _authorizationScopeResolver;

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
        _contextAccessor = serviceFactory.GetService<IHttpContextAccessor>();
        _authorizationScopeResolver = serviceFactory.GetService<IAuthorizationScopeResolver>();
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
            HttpContext? httpContext = _contextAccessor.HttpContext;

            if (httpContext is null)
            {
                context.Fail();
                return;
            }

            AuthorizationOperationScope? operation = await _authorizationScopeResolver.ResolveAsync(
                    httpContext,
                    cancellationToken);

            if (operation is null || operation.Scope is not
                (AuthorizationScope.Platform or AuthorizationScope.Organisation))
            {
                _logger.LogWarning("Authorization denied. UserId: {UserId}, Endpoint: {Endpoint}, Reason: {Reason}",
                    userId,
                    routeClaim,
                    "SharedOperationScopeUnresolved");

                context.Fail();
                return;
            }

            scope = operation.Scope;
            requestedOrganisationId = operation.OrganisationId;
        }

        // Compare the requested Organisation with the selected Organisation.
        bool sameOrganisation = scopeAttribute.Scope == AuthorizationScope.Organisation
            || (scope == AuthorizationScope.Organisation && !string.IsNullOrWhiteSpace(requestedOrganisationId)
            && string.Equals(requestedOrganisationId, organisationId, StringComparison.Ordinal));

        bool hasClaim = scope switch
        {
            AuthorizationScope.Platform =>
                platformHasClaim,

            AuthorizationScope.Organisation =>
                organisationHasClaim && sameOrganisation,

            _ => false
        };

        hasClaim = hasClaim && !isBlacklisted;

        _logger.LogInformation("Authorization evaluated. UserId: {UserId}, Endpoint: {Endpoint}, HttpMethod: {HttpMethod}, Scope: {Scope}, SelectedOrganisationId: {SelectedOrganisationId}, TargetOrganisationId: {TargetOrganisationId}, PlatformRoleGrant: {PlatformRoleGrant}, PlatformUserGrant: {PlatformUserGrant}, OrganisationRoleGrant: {OrganisationRoleGrant}, OrganisationUserGrant: {OrganisationUserGrant}, Blacklisted: {Blacklisted}, Allowed: {Allowed}",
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
}