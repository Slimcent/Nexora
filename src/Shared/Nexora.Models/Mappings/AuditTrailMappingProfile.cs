using System.Text.Json;
using AutoMapper;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Auditing;

namespace Nexora.Models.Mappings;

public class AuditTrailMappingProfile : Profile
{
    public AuditTrailMappingProfile()
    {
        CreateMap<AuditEventRequest, AuditTrail>(MemberList.Source)
            .ForSourceMember(x => x.Outcome, options => options.DoNotValidate())
            .ForMember(x => x.Outcome, options => options.Ignore());

        CreateMap<AuditTrail, AuditTrailResponse>()
            .ForMember(x => x.Outcome, options => options.MapFrom(x => x.Outcome.Name))
            .ForMember(x => x.OldValues, options => options.MapFrom(x => DeserializeValues(x.OldValues)))
            .ForMember(x => x.NewValues, options => options.MapFrom(x => DeserializeValues(x.NewValues)));

        CreateMap<AuditLocation, AuditLocationResponse>();
    }

    private static Dictionary<string, JsonElement>? DeserializeValues(string? values)
    {
        return values is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(values);
    }
}