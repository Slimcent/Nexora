using Nexora.Models.Pagination;

namespace Nexora.Models.Dtos.Requests;

public class AuditTrailRequest : RequestParameters
{
    public string? ActorUserId { get; set; }
    public string? ActorUsername { get; set; }
    public string? EndpointName { get; set; }
    public string? EventName { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Outcome { get; set; }
    public string? CorrelationId { get; set; }
    public string? IpAddress { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}