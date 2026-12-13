using AutoMapper;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Menus;

namespace Nexora.Models.Mappings;

public sealed class MenuMappingProfile : Profile
{
    public MenuMappingProfile()
    {
        CreateMap<CreateUpdateMenuRequest, Menu>(MemberList.Source);
        CreateMap<MenuClaim, MenuClaimResponse>().ForMember(x => x.Name, options => options.MapFrom(x => x.ClaimValue));
        CreateMap<Menu, MenuResponse>()
            .ForMember(x => x.ClaimCount, options => options.MapFrom(x => x.MenuClaims.LongCount()))
            .ForMember(x => x.Claims, options => options.MapFrom(x => x.MenuClaims.OrderBy(c => c.ClaimValue).ThenBy(c => c.Id)));
    }
}