using AutoMapper;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Mappings;

public class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<CreateUserRequest, ApplicationUser>().ConvertUsing(request => new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            GenderId = request.GenderId,
            UserTypeId = request.UserTypeId
        });

        CreateMap<ApplicationUser, CreateUserEmailRequest>().ConvertUsing(user => new CreateUserEmailRequest
        {
            UserId = user.Id,
            FirstName = user.FirstName,
            Email = user.Email
        });

        CreateProjection<ApplicationUserRole, UserRoleResponse>()
        .ForMember(d => d.Role, o => o.MapFrom(s => s.Role.Name))
        .ForMember(d => d.RoleCode, o => o.MapFrom(s => s.Role.Code))
        .ForMember(d => d.RoleTypeId, o => o.MapFrom(s => s.Role.RoleTypeId))
        .ForMember(d => d.RoleType, o => o.MapFrom(s => s.Role.RoleType.Name))
        .ForMember(d => d.OrganisationId, o => o.MapFrom(s => s.OrganisationMembership != null
            ? s.OrganisationMembership.OrganisationId : null))
        .ForMember(d => d.OrganisationName, o => o.MapFrom(s => s.OrganisationMembership != null
            ? s.OrganisationMembership.Organisation.Name : null))
        .ForMember(d => d.MembershipId, o => o.MapFrom(s => s.OrganisationMembershipId))
        .ForMember(d => d.MembershipActive, o => o.MapFrom(s => s.OrganisationMembership != null
            ? (bool?)s.OrganisationMembership.Active : null))
        .ForMember(d => d.Active, o => o.MapFrom(s => s.Active && s.Role.Active && s.Role.RoleType.Active));

        CreateProjection<ApplicationUser, UserResponse>()
            .ForMember(d => d.UserId, o => o.MapFrom(s => s.Id))
            .ForMember(d => d.UserType, o => o.MapFrom(s => s.UserType.Name))
            .ForMember(d => d.Gender, o => o.MapFrom(s => s.Gender!.Name))
            .ForMember(d => d.Roles, o => o.MapFrom(s => s.UserRoles.OrderBy(x => x.Role.Name).ThenBy(x => x.Id)));

        CreateMap<ApplicationUser, ToggledUserResponse>()
            .ForMember(d => d.UserId, o => o.MapFrom(s => s.Id));

        CreateMap<ApplicationUser, UnlockedUserResponse>()
            .ForMember(d => d.UserId, o => o.MapFrom(s => s.Id));
    }
}