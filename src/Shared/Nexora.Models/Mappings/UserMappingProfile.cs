using AutoMapper;
using Nexora.Models.Dtos.Requests;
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
    }
}