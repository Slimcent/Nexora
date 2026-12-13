using AutoMapper;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;

namespace Nexora.Models.Mappings;

public sealed class RolesMappingProfile : Profile
{
    public RolesMappingProfile()
    {
        CreateMap<ApplicationRole, RoleResponse>()
            .ForMember(response => response.Name, options => options.NullSubstitute(string.Empty))
            .ForMember(response => response.RoleTypeCode, options => options.MapFrom(role => role.RoleType.Code))
            .ForMember(response => response.ClaimCount, options => options.Ignore())
            .ForMember(response => response.UserCount, options => options.Ignore());

        CreateMap<Permission, PermissionResponse>()
            .ForMember(response => response.Code, options => options.MapFrom(permission => permission.ClaimValue))
            .ForMember(response => response.RoleTypeCode, options => options.MapFrom(permission => permission.RoleType.Code))
            .ForMember(response => response.ReservedForSuperAdmin, options => options.MapFrom(permission =>
                SeedingConstants.Administration.PermissionCodes.Contains(permission.ClaimValue, StringComparer.OrdinalIgnoreCase)));

        ConfigureWriteMap(CreateMap<CreateRoleRequest, ApplicationRole>());
        ConfigureWriteMap(CreateMap<UpdateRoleRequest, ApplicationRole>());
    }

    private static void ConfigureWriteMap<TRequest>(IMappingExpression<TRequest, ApplicationRole> mapping)
    {
        mapping
            .ForMember(role => role.Id, options => options.Ignore())
            .ForMember(role => role.NormalizedName, options => options.Ignore())
            .ForMember(role => role.ConcurrencyStamp, options => options.Ignore())
            .ForMember(role => role.RoleTypeId, options => options.Ignore())
            .ForMember(role => role.RoleType, options => options.Ignore())
            .ForMember(role => role.IsSystemDefined, options => options.Ignore())
            .ForMember(role => role.Active, options => options.Ignore())
            .ForMember(role => role.CreatedBy, options => options.Ignore())
            .ForMember(role => role.UpdatedBy, options => options.Ignore())
            .ForMember(role => role.CreatedAt, options => options.Ignore())
            .ForMember(role => role.UpdatedAt, options => options.Ignore())
            .ForMember(role => role.RoleClaims, options => options.Ignore())
            .ForMember(role => role.UserRoles, options => options.Ignore());
    }
}