using AutoMapper;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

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

        CreateMap<CreateStaffRequest, Staff>().ConvertUsing(request => new Staff());

        CreateMap<CreateOrganisationRequest, CreateUserRequest>()
            .ForMember(x => x.UserTypeId, options => options.Ignore())
            .ForMember(x => x.RoleId, options => options.Ignore());

        CreateMap<CreateOrganisationRequest, Organisation>().ConvertUsing(request => new Organisation
        {
            Name = request.Name.Trim(),
            Description = request.Description == null ? null : request.Description.Trim()
        });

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

        CreateMap<UpdateOrganisationRequest, Organisation>(MemberList.None)
            .ForMember(x => x.Name, options => options.MapFrom(x => x.Name.Trim()))
            .ForMember(x => x.Description, options => { options.PreCondition(x => x.HasDescription); options.MapFrom(x => x.Description == null ? null : x.Description.Trim()); });

        CreateMap<ApplicationUser, CreateUserEmailRequest>().ConvertUsing(user => new CreateUserEmailRequest
        {
            UserId = user.Id,
            FirstName = user.FirstName,
            Email = user.Email
        });
    }
}