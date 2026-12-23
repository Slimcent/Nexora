using Nexora.Api.Documentation.Definitions.Keys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexora.Api.Extensions;
using Nexora.Api.Documentation.Attributes;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;

namespace Nexora.Api.Controllers;

[ApiController]
[Route("api/audit-trails")]
public sealed class AuditTrailController(IAuditTrailService auditTrailService) : BaseController
{
    [Authorize(Policy = "Authorization")]
    [AuthorizationScope(AuthorizationScope.Platform)]
    [HttpGet("get-audit-trails", Name = "get-audit-trails")]
    [ApiDocumentation(AuditTrailDocumentationKeys.GetAuditTrails)]
    public async Task<IActionResult> GetAuditTrails([FromQuery] AuditTrailRequest request)
    {
        Result<PagedResponse<AuditTrailResponse>> result = await auditTrailService.GetAuditTrails(request);
        return result.ToActionResult(HttpContext);
    }
}