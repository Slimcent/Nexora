using System.Text.Json.Serialization;

namespace Nexora.Models.Dtos.Requests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateStaffRequest
{
    public required string StaffId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public long? GenderId { get; set; }
    public string? JobTitle
    {
        get;
        set
        {
            field = value;
            HasJobTitle = true;
        }
    }

    internal bool HasJobTitle { get; private set; }
    public UpdateAddressRequest? Address { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateOrganisationRequest
{
    public required string OrganisationId { get; set; }
    public required string Name { get; set; }
    public string? Description
    {
        get;
        set
        {
            field = value;
            HasDescription = true;
        }
    }

    internal bool HasDescription { get; private set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateAddressRequest
{
    private readonly HashSet<string> _providedFields = [];

    public string? Street { get; set { field = value; _providedFields.Add(nameof(Street)); } }
    public string? HouseNumber { get; set { field = value; _providedFields.Add(nameof(HouseNumber)); } }
    public string? AddressLine2 { get; set { field = value; _providedFields.Add(nameof(AddressLine2)); } }
    public string? City { get; set { field = value; _providedFields.Add(nameof(City)); } }
    public string? State { get; set { field = value; _providedFields.Add(nameof(State)); } }
    public string? PostalCode { get; set { field = value; _providedFields.Add(nameof(PostalCode)); } }
    public string? Country { get; set { field = value; _providedFields.Add(nameof(Country)); } }

    internal bool HasFields => _providedFields.Count > 0;
    internal bool Includes(string propertyName) => _providedFields.Contains(propertyName);
}