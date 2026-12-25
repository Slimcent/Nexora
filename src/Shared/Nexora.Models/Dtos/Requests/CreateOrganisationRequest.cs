using System.Text.Json.Serialization;

namespace Nexora.Models.Dtos.Requests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateOrganisationRequest
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string Password { get; set; }
    public required string PhoneNumber { get; set; }
    public required int GenderId { get; set; }
}