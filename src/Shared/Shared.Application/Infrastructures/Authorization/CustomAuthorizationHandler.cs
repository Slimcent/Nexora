using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Enums;
using Nexora.Models.Extensions;
using Shared.Application.Interfaces;
using System.Security.Claims;

namespace Shared.Application.Infrastructures.Authorization;

public class CustomAuthorizationHandler : AuthorizationHandler<AuthorizationRequirement>
{
    private readonly IHttpContextAccessor _contextAccessor;
    private readonly IRepository<ApplicationUser> _userRepo;
    private readonly IRepository<ApplicationUserRole> _userRoleRepo;
    private readonly IRepository<ApplicationRoleClaim> _roleClaimRepo;
    private readonly IRepository<ApplicationUserClaim> _userClaimRepo;
    private readonly IRepository<UserClaimBlacklist> _blacklistRepo;
    private readonly ILogger<CustomAuthorizationHandler> _logger;

    public CustomAuthorizationHandler(IServiceFactory serviceFactory)
    {
        IUnitOfWork unitOfWork = serviceFactory.GetService<IUnitOfWork>();

        _userRepo = unitOfWork.GetRepository<ApplicationUser>();
        _userRoleRepo = unitOfWork.GetRepository<ApplicationUserRole>();
        _roleClaimRepo = unitOfWork.GetRepository<ApplicationRoleClaim>();
        _userClaimRepo = unitOfWork.GetRepository<ApplicationUserClaim>();
        _blacklistRepo = unitOfWork.GetRepository<UserClaimBlacklist>();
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

        AuthorizationScopeAttribute? scopeAttribute = endpoint?
            .Metadata
            .GetMetadata<AuthorizationScopeAttribute>();

        if (scopeAttribute is null)
        {
            context.Fail();
            return;
        }

        CancellationToken cancellationToken = _contextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;

        ApplicationUser? user = await _userRepo.GetQueryable(x => x.Id == userId && x.Active)
            .Include(x => x.UserType)
            .SingleOrDefaultAsync(cancellationToken);

        if (user?.UserType is not { Active: true })
        {
            context.Fail();
            return;
        }

        bool isStaff = user.UserType.Code == AppConstants.UserTypes.StaffCode;
        bool isCustomer = user.UserType.Code == AppConstants.UserTypes.CustomerCode;

        if (!isStaff && !isCustomer)
        {
            context.Fail();
            return;
        }

        List<Claim> organisationClaims = context.User.FindAll("organisation_id").ToList();

        if (organisationClaims.Count > 1)
        {
            context.Fail();
            return;
        }

        string? organisationId = organisationClaims.FirstOrDefault()?.Value;
        string? organisationRoleId = null;

        AuthorizationScope scope = scopeAttribute.Scope;

        bool platformHasClaim = false;
        bool organisationHasClaim = false;

        // Platform claims.
        if (isStaff)
        {
            ApplicationUserRole? userRole = await _userRoleRepo.GetQueryable(x => x.UserId == userId
                && x.OrganisationMembershipId == null && x.Active
                && x.Role.Active && x.Role.RoleType.Active
                && x.Role.RoleType.Code == AppConstants.RoleTypes.PlatformCode)
                .Include(x => x.Role).ThenInclude(x => x.RoleClaims)
                .SingleOrDefaultAsync(cancellationToken);

            List<ApplicationUserClaim> userClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId
                && x.OrganisationMembershipId == null && x.Active)
                .ToListAsync(cancellationToken);

            bool userRoleHasClaim = userRole is not null
                && userRole.Role.RoleClaims.Any(roleClaim => roleClaim.Active
                    && roleClaim.ClaimValue != null
                    && roleClaim.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

            bool userClaimHasClaim = userClaims.Any(x => x.ClaimValue != null
                && x.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

            platformHasClaim = userRoleHasClaim || userClaimHasClaim;
        }

        // Organisation claims.
        if (isCustomer && (scope == AuthorizationScope.Organisation || scope == AuthorizationScope.Both)
            && Guid.TryParseExact(organisationId, "D", out Guid selectedOrganisationId))
        {
            organisationId = selectedOrganisationId.ToString("D");

            ApplicationUserRole? userRole = await _userRoleRepo.GetQueryable(x => x.UserId == userId
                && x.OrganisationMembershipId != null && x.Active
                && x.OrganisationMembership!.OrganisationId == organisationId
                && x.OrganisationMembership.Active
                && x.OrganisationMembership.IsCurrent
                && x.OrganisationMembership.Organisation.Active
                && x.Role.Active && x.Role.RoleType.Active
                && x.Role.RoleType.Code == AppConstants.RoleTypes.OrganisationCode)
                .SingleOrDefaultAsync(cancellationToken);

            if (userRole is not null)
            {
                organisationRoleId = userRole.RoleId;

                List<ApplicationRoleClaim> roleClaims = await _roleClaimRepo.GetQueryable(x => x.RoleId == userRole.RoleId
                    && x.Active)
                    .ToListAsync(cancellationToken);

                List<ApplicationUserClaim> userClaims = await _userClaimRepo.GetQueryable(x => x.UserId == userId
                    && x.OrganisationMembershipId == userRole.OrganisationMembershipId && x.Active)
                    .ToListAsync(cancellationToken);

                bool organisationRoleHasClaim = roleClaims.Any(x => x.ClaimValue != null
                    && x.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

                bool organisationUserHasClaim = userClaims.Any(x => x.ClaimValue != null
                    && x.ClaimValue.Trim().ToLowerInvariant() == routeClaim);

                organisationHasClaim = organisationRoleHasClaim || organisationUserHasClaim;
            }
        }

        // User, organisation role and organisation blacklists.
        bool isBlacklisted = await _blacklistRepo.GetQueryable(x => x.Claim.Trim().ToLower() == routeClaim)
            .AnyAsync(x => (x.UserId == userId && x.OrganisationId == null && x.RoleId == null)
                || (organisationRoleId != null && x.OrganisationId == organisationId
                    && ((x.UserId == userId && x.RoleId == null)
                        || (x.UserId == null && x.RoleId == organisationRoleId)
                        || (x.UserId == null && x.RoleId == null)
                    )),
                cancellationToken);

        bool hasClaim = scope switch
        {
            AuthorizationScope.Platform => platformHasClaim,
            AuthorizationScope.Organisation => platformHasClaim || organisationHasClaim,
            AuthorizationScope.Both => platformHasClaim || organisationHasClaim,
            _ => false
        };

        if (hasClaim && !isBlacklisted)
        {
            _logger.LogInformation("Authorization succeeded for user {UserId}. Required claim: {RouteClaim}",
                userId, routeClaim);

            context.Succeed(requirement);
            return;
        }

        _logger.LogWarning("Authorization denied for user {UserId}. Required claim: {RouteClaim}",
            userId, routeClaim);

        context.Fail();
    }
}