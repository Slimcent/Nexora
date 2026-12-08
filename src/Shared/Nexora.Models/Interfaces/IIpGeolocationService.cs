using Nexora.Models.Dtos.Responses;

namespace Nexora.Models.Interfaces;

public interface IIpGeolocationService
{
    Task<IpGeolocationResponse?> GetLocation(string ipAddress, CancellationToken cancellationToken);
}