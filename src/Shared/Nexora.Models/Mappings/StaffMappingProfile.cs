using AutoMapper;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;

namespace Nexora.Models.Mappings;

public sealed class StaffMappingProfile : Profile
{
    public StaffMappingProfile()
    {
        CreateMap<CreateStaffRequest, Staff>().ConvertUsing(request => new Staff());

        CreateMap<UpdateStaffRequest, ApplicationUser>(MemberList.None)
            .ForMember(x => x.FirstName, options => { options.PreCondition(x => x.FirstName is not null); options.MapFrom(x => x.FirstName!.Trim()); })
            .ForMember(x => x.LastName, options => { options.PreCondition(x => x.LastName is not null); options.MapFrom(x => x.LastName!.Trim()); })
            .ForMember(x => x.GenderId, options => options.PreCondition(x => x.GenderId.HasValue))
            .ForMember(x => x.Address, options => options.Ignore());

        CreateMap<UpdateStaffRequest, Staff>(MemberList.None)
            .ForMember(x => x.JobTitle, options => { options.PreCondition(x => x.HasJobTitle); options.MapFrom(x => x.JobTitle == null ? null : x.JobTitle.Trim()); });

        CreateMap<UpdateAddressRequest, Address>(MemberList.None)
            .AddTransform<string?>(value => value == null ? null : value.Trim())
            .ForAllMembers(options => options.PreCondition(source => source.Includes(options.DestinationMember.Name)));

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
    }
}