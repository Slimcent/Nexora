using AutoMapper;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Mappings
{
    public class OrganisationMappingProfile : Profile
    {
        public OrganisationMappingProfile()
        {
            CreateMap<CreateOrganisationRequest, CreateUserRequest>()
                .ForMember(x => x.UserTypeId, options => options.Ignore())
                .ForMember(x => x.RoleId, options => options.Ignore());

            CreateMap<CreateOrganisationRequest, Organisation>().ConvertUsing(request => new Organisation
            {
                Name = request.Name.Trim(),
                Description = request.Description == null ? null : request.Description.Trim()
            });

            CreateMap<UpdateOrganisationRequest, Organisation>(MemberList.None)
                .ForMember(x => x.Name, options => options.MapFrom(x => x.Name.Trim()))
                .ForMember(x => x.Description, options => { options.PreCondition(x => x.HasDescription); options.MapFrom(x => x.Description == null ? null : x.Description.Trim()); });

            CreateMap<ApplicationUserRole, UserOrganisationResponse>()
                .ForMember(dest => dest.OrganisationId, opt => opt.MapFrom(src => src.OrganisationMembership!.OrganisationId))
                .ForMember(dest => dest.OrganisationName, opt => opt.MapFrom(src => src.OrganisationMembership!.Organisation.Name))
                .ForMember(dest => dest.Description, opt => opt.MapFrom(src => src.OrganisationMembership!.Organisation.Description))
                .ForMember(dest => dest.MembershipId, opt => opt.MapFrom(src => src.OrganisationMembership!.Id))
                .ForMember(dest => dest.Role, opt => opt.MapFrom(src => src.Role.Name))
                .ForMember(dest => dest.RoleCode, opt => opt.MapFrom(src => src.Role.Code))
                .ForMember(dest => dest.IsCurrent, opt => opt.MapFrom(src => src.OrganisationMembership!.IsCurrent));

            CreateMap<ApplicationUserRole, OrganisationMemberResponse>()
                .ForMember(dest => dest.OrganisationId, opt => opt.MapFrom(src => src.OrganisationMembership!.OrganisationId))
                .ForMember(dest => dest.MembershipId, opt => opt.MapFrom(src => src.OrganisationMembership!.Id))
                .ForMember(dest => dest.FirstName, opt => opt.MapFrom(src => src.User.FirstName))
                .ForMember(dest => dest.LastName, opt => opt.MapFrom(src => src.User.LastName))
                .ForMember(dest => dest.Email, opt => opt.MapFrom(src => src.User.Email))
                .ForMember(dest => dest.RoleName, opt => opt.MapFrom(src => src.Role.Name))
                .ForMember(dest => dest.RoleCode, opt => opt.MapFrom(src => src.Role.Code))
                .ForMember(dest => dest.MembershipActive, opt => opt.MapFrom(src => src.OrganisationMembership!.Active))
                .ForMember(dest => dest.IsCurrent, opt => opt.MapFrom(src => src.OrganisationMembership!.IsCurrent))
                .ForMember(dest => dest.CreatedAt, opt => opt.MapFrom(src => src.OrganisationMembership!.CreatedAt));

            CreateMap<Organisation, OrganisationResponse>()
                .ForMember(dest => dest.OrganisationId, opt => opt.MapFrom(src => src.Id))
                .ForMember(dest => dest.PlanId, opt => opt.MapFrom(src => src.Subscriptions.Where(x => x.IsCurrent).Select(x => x.PlanId).FirstOrDefault()))
                .ForMember(dest => dest.PlanName, opt => opt.MapFrom(src => src.Subscriptions.Where(x => x.IsCurrent).Select(x => x.Plan.Name).FirstOrDefault()))
                .ForMember(dest => dest.SubscriptionStatus, opt => opt.MapFrom(src => src.Subscriptions.Where(x => x.IsCurrent).Select(x => x.Status.Name).FirstOrDefault()))
                .ForMember(dest => dest.TotalMembers, opt => opt.Ignore())
                .ForMember(dest => dest.ActiveMembers, opt => opt.Ignore())
                .ForMember(dest => dest.Members, opt => opt.Ignore());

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
}