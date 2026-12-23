using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Interfaces;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Extensions;

namespace Shared.Application.Extensions
{
    public static class PermissionAccess
    {
        public static async Task<bool> IsOrganisationAccessValid(string? organisationId, IHttpContextAccessor _httpContextAccessor, IUnitOfWork _unitOfWork)
        {
            if (_httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated != true)
                return false;

            string? userId = _httpContextAccessor.HttpContext?.User.GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return false;

            ApplicationUser? user = await _unitOfWork.GetRepository<ApplicationUser>().GetSingleByAsync(x => x.Id == userId && x.Active,
                    include: query => query.Include(x => x.UserType));

            if (user?.UserType is not { Active: true })
                return false;

            // Staff can access Organisation resources.
            if (user.UserType.Code == AppConstants.UserTypes.StaffCode)
            {
                return true;
            }

            // Customers can only access their selected Organisation.
            if (user.UserType.Code == AppConstants.UserTypes.CustomerCode)
            {
                if (!Guid.TryParseExact(organisationId, "D", out Guid requestedOrganisationId))
                    return false;

                string[] organisationClaims = _httpContextAccessor.HttpContext?.User.GetClaims()
                    .Where(x => x.Type == "organisation_id")
                    .Select(x => x.Value)
                    .Take(2)
                    .ToArray() ?? [];

                if (organisationClaims.Length != 1)
                    return false;

                if (!Guid.TryParseExact(organisationClaims[0], "D", out Guid selectedOrganisationId)
                    || selectedOrganisationId != requestedOrganisationId)
                {
                    return false;
                }

                return await _unitOfWork.GetRepository<OrganisationMembership>().GetQueryable(x => x.UserId == userId
                    && x.OrganisationId == requestedOrganisationId.ToString("D") && x.Active && x.IsCurrent && x.Organisation.Active)
                    .AnyAsync(_httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);
            }

            return false;
        }

        public static string PermissionErrorMessage()
        {
            return "You are not permitted to access the requested resource.";
        }
    }
}