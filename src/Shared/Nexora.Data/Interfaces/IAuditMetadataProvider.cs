using Nexora.Data.Infrastructure.Auditing;

namespace Nexora.Data.Interfaces;

public interface IAuditMetadataProvider
{
    AuditMetadata GetMetadata();

    string? GetActorUserId() => GetMetadata().ActorUserId;
    string? GetActorUsername() => GetMetadata().ActorUsername;
    string? GetEndpointName() => GetMetadata().EndpointName;
    string? GetHttpMethod() => GetMetadata().HttpMethod;
    string? GetIpAddress() => GetMetadata().IpAddress;
    string? GetUserAgent() => GetMetadata().UserAgent;
    string? GetCorrelationId() => GetMetadata().CorrelationId;
    string? GetIpCountry() => GetMetadata().IpCountry;
    string? GetIpRegion() => GetMetadata().IpRegion;
    string? GetIpCity() => GetMetadata().IpCity;
    double? GetIpLatitude() => GetMetadata().IpLatitude;
    double? GetIpLongitude() => GetMetadata().IpLongitude;
    double? GetDeviceLatitude() => GetMetadata().DeviceLatitude;
    double? GetDeviceLongitude() => GetMetadata().DeviceLongitude;
    double? GetDeviceAccuracyMeters() => GetMetadata().DeviceAccuracyMeters;
    DateTime? GetDeviceLocationCapturedAt() => GetMetadata().DeviceLocationCapturedAt;
}