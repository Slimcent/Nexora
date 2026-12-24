namespace Nexora.Models.Dtos.Responses;

public sealed class StaffDetailsResponse
{
    public string StaffId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string UserType { get; set; } = string.Empty;
    public string? Gender { get; set; }
    public string? JobTitle { get; set; }
    public bool StaffActive { get; set; }
    public bool UserActive { get; set; }
    public StaffAddressResponse? Address { get; set; }
    public List<StaffRoleResponse> PlatformRoles { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class StaffAddressResponse
{
    public string? Street { get; set; }
    public string? HouseNumber { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
}

public sealed class StaffRoleResponse
{
    public string RoleId { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string Code { get; set; } = string.Empty;
    public bool Active { get; set; }
}