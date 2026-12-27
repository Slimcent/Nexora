using AutoMapper;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.SubscriptionManagement;

public class OrganisationInvitationMappingProfile : Profile
{
    public OrganisationInvitationMappingProfile()
    {
        CreateMap<OrganisationInvitation, OrganisationInvitationResponse>()
            .ForMember(dest => dest.InvitationId, opt => opt.MapFrom(src => src.Id))
            .ForMember(dest => dest.OrganisationName, opt => opt.MapFrom(src => src.Organisation.Name))
            .ForMember(dest => dest.Role, opt => opt.MapFrom(src => src.Role.Name))
            .ForMember(dest => dest.InvitationStatus, opt => opt.MapFrom(src => src.InvitationStatus.Name));

        CreateMap<OrganisationInvitation, ValidateInvitationResponse>()
            .ForMember(dest => dest.InvitationId, opt => opt.MapFrom(src => src.Id))
            .ForMember(dest => dest.OrganisationName, opt => opt.MapFrom(src => src.Organisation.Name))
            .ForMember(dest => dest.Role, opt => opt.MapFrom(src => src.Role.Name))
            .ForMember(dest => dest.UserExists, opt => opt.Ignore());

        CreateMap<Organisation, OrganisationInvitationsResponse>()
            .ForMember(dest => dest.OrganisationId, opt => opt.MapFrom(src => src.Id))
            .ForMember(dest => dest.OrganisationName, opt => opt.MapFrom(src => src.Name))
            .ForMember(dest => dest.Statistics, opt => opt.Ignore())
            .ForMember(dest => dest.Invitations, opt => opt.Ignore());
    }
}