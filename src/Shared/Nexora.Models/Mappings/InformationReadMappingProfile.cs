using AutoMapper;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Mappings;

public sealed class InformationReadMappingProfile : Profile
{
    public InformationReadMappingProfile()
    {
        CreateProjection<Address, StaffAddressResponse>();
        CreateProjection<ApplicationUserRole, StaffRoleResponse>()
            .ForMember(x => x.Name, options => options.MapFrom(x => x.Role.Name))
            .ForMember(x => x.Code, options => options.MapFrom(x => x.Role.Code))
            .ForMember(x => x.Active, options => options.MapFrom(x => x.Active && x.Role.Active && x.Role.RoleType.Active));
        CreateProjection<Staff, StaffDetailsResponse>()
            .ForMember(x => x.StaffId, options => options.MapFrom(x => x.Id))
            .ForMember(x => x.FirstName, options => options.MapFrom(x => x.User.FirstName))
            .ForMember(x => x.LastName, options => options.MapFrom(x => x.User.LastName))
            .ForMember(x => x.Email, options => options.MapFrom(x => x.User.Email))
            .ForMember(x => x.UserType, options => options.MapFrom(x => x.User.UserType.Code))
            .ForMember(x => x.Gender, options => options.MapFrom(x => x.User.Gender == null ? null : x.User.Gender.Name))
            .ForMember(x => x.StaffActive, options => options.MapFrom(x => x.Active))
            .ForMember(x => x.UserActive, options => options.MapFrom(x => x.User.Active))
            .ForMember(x => x.Address, options => options.MapFrom(x => x.User.Address))
            .ForMember(x => x.PlatformRoles, options => options.MapFrom(x => x.User.UserRoles
                .Where(role => role.Role.RoleType.Code == AppConstants.RoleTypes.PlatformCode).OrderBy(role => role.Role.Name).ThenBy(role => role.RoleId)));

        CreateProjection<Organisation, OrganisationDetailsResponse>()
            .ForMember(x => x.OrganisationId, options => options.MapFrom(x => x.Id))
            .ForMember(x => x.Members, options => options.Ignore())
            .ForMember(x => x.MembershipStatistics, options => options.Ignore())
            .ForMember(x => x.CurrentSubscription, options => options.Ignore())
            .ForMember(x => x.InvitationCount, options => options.MapFrom(x => x.Invitations.LongCount()));
        CreateProjection<PlanEntitlement, OrganisationPlanEntitlementResponse>();
        CreateProjection<Subscription, OrganisationSubscriptionResponse>()
            .ForMember(x => x.SubscriptionId, options => options.MapFrom(x => x.Id))
            .ForMember(x => x.SubscriptionStatus, options => options.MapFrom(x => x.Status.Name))
            .ForMember(x => x.Entitlement, options => options.MapFrom(x => x.Plan.Entitlement));
        CreateProjection<OrganisationQrUsage, OrganisationQrUsageResponse>()
            .ForMember(x => x.StaticQrCount, options => options.MapFrom(x => x.StaticCount))
            .ForMember(x => x.DynamicQrCount, options => options.MapFrom(x => x.DynamicCount))
            .ForMember(x => x.MaxStaticQrCodes, options => options.Ignore())
            .ForMember(x => x.MaxDynamicQrCodes, options => options.Ignore());
    }
}
