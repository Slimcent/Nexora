using System.Net.Http.Json;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Interfaces;

namespace Shared.Application.Services;

internal sealed class IpGeolocationService : IIpGeolocationService
{
    private readonly HttpClient _client;

    public IpGeolocationService(HttpClient client)
    {
        _client = client;
    }

    public async Task<IpGeolocationResponse?> GetLocation(string ipAddress, CancellationToken cancellationToken)
    {
        string encodedIpAddress = Uri.EscapeDataString(ipAddress);
        IpGeolocationResponse? response = await _client.GetFromJsonAsync<IpGeolocationResponse>(
            $"{encodedIpAddress}?fields=success,country,region,city,latitude,longitude", cancellationToken);

        return response is { Success: true } ? response : null;
    }
}