using System.Text.Json.Serialization;

namespace Nexora.Models.Dtos.Requests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ToggleStaffStatusRequest
{
    public required string StaffId { get; set; }
}