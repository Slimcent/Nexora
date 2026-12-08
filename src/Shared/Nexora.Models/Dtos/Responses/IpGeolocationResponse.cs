namespace Nexora.Models.Dtos.Responses;

public sealed class IpGeolocationResponse
{
    public bool Success { get; set; }
    public string? Country { get; set; }
    public string? Region { get; set; }
    public string? City { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}