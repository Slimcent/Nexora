using System.Text.Json;

namespace Nexora.Models.Dtos.Responses;

public class AuditTrailResponse
{
    public string Id { get; set; } = string.Empty;
    public string? ActorUserId { get; set; }
    public string? ActorUsername { get; set; }
    public string? EndpointName { get; set; }
    public string? EventName { get; set; }
    public string? HttpMethod { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Outcome { get; set; }
    public string? Description { get; set; }
    public Dictionary<string, JsonElement>? OldValues { get; set; }
    public Dictionary<string, JsonElement>? NewValues { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? CorrelationId { get; set; }
    public AuditLocationResponse? Location { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLocationResponse
{
    public string? IpCountry { get; set; }
    public string? IpRegion { get; set; }
    public string? IpCity { get; set; }
    public double? IpLatitude { get; set; }
    public double? IpLongitude { get; set; }
    public double? DeviceLatitude { get; set; }
    public double? DeviceLongitude { get; set; }
    public double? DeviceAccuracyMeters { get; set; }
    public DateTime? DeviceLocationCapturedAt { get; set; }
}