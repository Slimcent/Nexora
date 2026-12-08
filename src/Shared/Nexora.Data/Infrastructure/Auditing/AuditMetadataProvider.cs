using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using Nexora.Data.Interfaces;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;

namespace Nexora.Data.Infrastructure.Auditing;

internal sealed class AuditMetadataProvider : IAuditMetadataProvider
{
    private readonly IHttpContextAccessor? _accessor;
    private readonly ICurrentUser? _currentUser;

    public AuditMetadataProvider(IHttpContextAccessor? accessor, ICurrentUser? currentUser)
    {
        _accessor = accessor;
        _currentUser = currentUser;
    }

    public AuditMetadata GetMetadata()
    {
        HttpContext? context = _accessor?.HttpContext;
        IPAddress? ipAddress = context?.Connection.RemoteIpAddress;
        if (ipAddress?.IsIPv4MappedToIPv6 == true)
        {
            ipAddress = ipAddress.MapToIPv4();
        }

        bool authenticated = _currentUser?.IsAuthenticated == true;
        double? deviceLatitude = ReadHeaderNumber(context, AppConstants.Http.DeviceLocationHeaders.Latitude,
            -AppConstants.Location.MaxLatitude, AppConstants.Location.MaxLatitude);
        double? deviceLongitude = ReadHeaderNumber(context, AppConstants.Http.DeviceLocationHeaders.Longitude,
            -AppConstants.Location.MaxLongitude, AppConstants.Location.MaxLongitude);
        bool hasDeviceCoordinates = deviceLatitude.HasValue && deviceLongitude.HasValue;

        return new AuditMetadata
        {
            ActorUserId = authenticated ? Limit(_currentUser!.UserId, 36) : null,
            ActorUsername = authenticated ? Limit(_currentUser!.Username, 256) : null,
            EndpointName = Limit(context?.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName, 200),
            HttpMethod = Limit(context?.Request.Method, 10),
            IpAddress = Limit(ipAddress?.ToString(), 45),
            UserAgent = Limit(context?.Request.Headers.UserAgent.ToString(), 512),
            CorrelationId = Limit(context?.Items[RequestContextKeys.CorrelationId] as string ?? context?.TraceIdentifier, 100),
            IpCountry = Limit(context?.Items[RequestContextKeys.IpCountry] as string, AppConstants.Location.MaxCountryLength),
            IpRegion = Limit(context?.Items[RequestContextKeys.IpRegion] as string, AppConstants.Location.MaxLocalityLength),
            IpCity = Limit(context?.Items[RequestContextKeys.IpCity] as string, AppConstants.Location.MaxLocalityLength),
            IpLatitude = context?.Items[RequestContextKeys.IpLatitude] is double latitude
                && latitude is >= -AppConstants.Location.MaxLatitude and <= AppConstants.Location.MaxLatitude ? latitude : null,
            IpLongitude = context?.Items[RequestContextKeys.IpLongitude] is double longitude
                && longitude is >= -AppConstants.Location.MaxLongitude and <= AppConstants.Location.MaxLongitude ? longitude : null,
            DeviceLatitude = hasDeviceCoordinates ? deviceLatitude : null,
            DeviceLongitude = hasDeviceCoordinates ? deviceLongitude : null,
            DeviceAccuracyMeters = hasDeviceCoordinates
                ? ReadHeaderNumber(context, AppConstants.Http.DeviceLocationHeaders.Accuracy, 0, double.MaxValue) : null,
            DeviceLocationCapturedAt = hasDeviceCoordinates ? ReadCaptureTime(context) : null
        };
    }

    private static double? ReadHeaderNumber(HttpContext? context, string name, double minimum, double maximum)
    {
        string? value = ReadSingleHeader(context, name);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
            && result >= minimum && result <= maximum ? result : null;
    }

    private static DateTime? ReadCaptureTime(HttpContext? context) =>
        DateTimeOffset.TryParseExact(ReadSingleHeader(context, AppConstants.Http.DeviceLocationHeaders.CapturedAt),
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out DateTimeOffset result) ? result.UtcDateTime : null;

    private static string? ReadSingleHeader(HttpContext? context, string name) =>
        context is not null && context.Request.Headers.TryGetValue(name, out StringValues values) && values.Count == 1
            ? values[0] : null;

    private static string? Limit(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= length ? value : value[..length];
}