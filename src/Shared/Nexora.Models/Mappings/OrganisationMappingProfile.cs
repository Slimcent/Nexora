using AutoMapper;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Mappings
{
    public class OrganisationMappingProfile : Profile
    {
        public OrganisationMappingProfile()
        {
            CreateMap<ApplicationUserRole, UserOrganisationResponse>()
                .ForMember(dest => dest.OrganisationId, opt => opt.MapFrom(src => src.OrganisationMembership!.OrganisationId))
                .ForMember(dest => dest.OrganisationName, opt => opt.MapFrom(src => src.OrganisationMembership!.Organisation.Name))
                .ForMember(dest => dest.Description, opt => opt.MapFrom(src => src.OrganisationMembership!.Organisation.Description))
                .ForMember(dest => dest.MembershipId, opt => opt.MapFrom(src => src.OrganisationMembership!.Id))
                .ForMember(dest => dest.Role, opt => opt.MapFrom(src => src.Role.Name))
                .ForMember(dest => dest.RoleCode, opt => opt.MapFrom(src => src.Role.Code))
                .ForMember(dest => dest.IsCurrent, opt => opt.MapFrom(src => src.OrganisationMembership!.IsCurrent));

            CreateMap<ApplicationUserRole, OrganisationMemberResponse>()
                .ForMember(dest => dest.MembershipId, opt => opt.MapFrom(src => src.OrganisationMembership!.Id))
                .ForMember(dest => dest.FirstName, opt => opt.MapFrom(src => src.User.FirstName))
                .ForMember(dest => dest.LastName, opt => opt.MapFrom(src => src.User.LastName))
                .ForMember(dest => dest.Email, opt => opt.MapFrom(src => src.User.Email))
                .ForMember(dest => dest.RoleName, opt => opt.MapFrom(src => src.Role.Name))
                .ForMember(dest => dest.RoleCode, opt => opt.MapFrom(src => src.Role.Code))
                .ForMember(dest => dest.MembershipActive, opt => opt.MapFrom(src => src.OrganisationMembership!.Active))
                .ForMember(dest => dest.IsCurrent, opt => opt.MapFrom(src => src.OrganisationMembership!.IsCurrent))
                .ForMember(dest => dest.CreatedAt, opt => opt.MapFrom(src => src.OrganisationMembership!.CreatedAt));
        }
    }
}