namespace Nexora.Models.Configurations;

public static class RequestContextKeys
{
    public const string CorrelationId = nameof(CorrelationId);
    public const string IpCountry = "IpCountry";
    public const string IpRegion = "IpRegion";
    public const string IpCity = "IpCity";
    public const string IpLatitude = "IpLatitude";
    public const string IpLongitude = "IpLongitude";
}