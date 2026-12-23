using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Pagination;
using Nexora.Models.Results;

namespace Shared.Application.Interfaces;

public interface IAuditTrailService
{
    Task<Result<PagedResponse<AuditTrailResponse>>> GetAuditTrails(AuditTrailRequest request);
    Task RecordEvent(AuditEventRequest request);
    Task RecordAuthenticationEvent(string eventName, string outcome, string description, ApplicationUser? user = null, string? attemptedUsername = null);
}