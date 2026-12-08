using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Interfaces;

namespace Nexora.Models.Middlewares;

public sealed class IpGeolocationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<IpGeolocationMiddleware> _logger;

    public IpGeolocationMiddleware(RequestDelegate next, ILogger<IpGeolocationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IIpGeolocationService ipGeolocationService)
    {
        IPAddress? remoteIpAddress = context.Connection.RemoteIpAddress;
        if (!ShouldResolveLocation(context.Request) || remoteIpAddress is null)
        {
            await _next(context);
            return;
        }

        if (remoteIpAddress.IsIPv4MappedToIPv6)
        {
            remoteIpAddress = remoteIpAddress.MapToIPv4();
        }

        if (IsPrivateOrReserved(remoteIpAddress))
        {
            await _next(context);
            return;
        }

        CancellationToken cancellationToken = context.RequestAborted;
        cancellationToken.ThrowIfCancellationRequested();

        IpGeolocationResponse? location = null;
        try
        {
            location = await ipGeolocationService.GetLocation(remoteIpAddress.ToString(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("IP geolocation lookup failed ({ExceptionType}).", exception.GetType().Name);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (location is not null)
        {
            StoreText(context, RequestContextKeys.IpCountry, location.Country, AppConstants.Location.MaxCountryLength);
            StoreText(context, RequestContextKeys.IpRegion, location.Region, AppConstants.Location.MaxLocalityLength);
            StoreText(context, RequestContextKeys.IpCity, location.City, AppConstants.Location.MaxLocalityLength);

            if (location.Latitude is >= -AppConstants.Location.MaxLatitude and <= AppConstants.Location.MaxLatitude)
            {
                context.Items[RequestContextKeys.IpLatitude] = location.Latitude.Value;
            }

            if (location.Longitude is >= -AppConstants.Location.MaxLongitude and <= AppConstants.Location.MaxLongitude)
            {
                context.Items[RequestContextKeys.IpLongitude] = location.Longitude.Value;
            }
        }

        await _next(context);
    }

    private static void StoreText(HttpContext context, string key, string? value, int maxLength)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Length <= maxLength)
        {
            context.Items[key] = value;
        }
    }

    private static bool ShouldResolveLocation(HttpRequest request) =>
        request.Path.StartsWithSegments("/api")
        && (HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
            || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method));

    private static bool IsPrivateOrReserved(IPAddress ipAddress)
    {
        if (IPAddress.IsLoopback(ipAddress))
        {
            return true;
        }

        byte[] bytes = ipAddress.GetAddressBytes();
        if (ipAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] is 0 or 10 or >= 224
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 192 && bytes[1] == 0 && bytes[2] is 0 or 2)
                || (bytes[0] == 192 && bytes[1] == 88 && bytes[2] == 99)
                || (bytes[0] == 198 && bytes[1] is 18 or 19)
                || (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100)
                || (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
        }

        if (ipAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Require global unicast and exclude special-purpose blocks within it.
            return (bytes[0] & 0xE0) != 0x20
                || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] <= 0x01)
                || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8)
                || (bytes[0] == 0x20 && bytes[1] == 0x02)
                || (bytes[0] == 0x3F && bytes[1] == 0xFF && bytes[2] <= 0x0F);
        }

        return true;
    }
}