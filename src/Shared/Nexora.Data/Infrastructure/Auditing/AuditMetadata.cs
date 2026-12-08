namespace Nexora.Data.Infrastructure.Auditing;

public sealed class AuditMetadata
{
    public string? ActorUserId { get; init; }
    public string? ActorUsername { get; init; }
    public string? EndpointName { get; init; }
    public string? HttpMethod { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public string? CorrelationId { get; init; }
    public string? IpCountry { get; init; }
    public string? IpRegion { get; init; }
    public string? IpCity { get; init; }
    public double? IpLatitude { get; init; }
    public double? IpLongitude { get; init; }
    public double? DeviceLatitude { get; init; }
    public double? DeviceLongitude { get; init; }
    public double? DeviceAccuracyMeters { get; init; }
    public DateTime? DeviceLocationCapturedAt { get; init; }
}