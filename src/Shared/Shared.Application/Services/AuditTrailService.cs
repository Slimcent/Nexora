using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Infrastructure.Auditing;
using Nexora.Data.Interfaces;
using Nexora.Data.Pagination;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Interfaces;

namespace Shared.Application.Services;

public class AuditTrailService(IServiceFactory serviceFactory) : IAuditTrailService
{
    private readonly IUnitOfWork _unitOfWork = serviceFactory.GetService<IUnitOfWork>();
    private readonly IMapper _mapper = serviceFactory.GetService<IMapper>();
    private readonly IAuditMetadataProvider _metadataProvider = serviceFactory.GetService<IAuditMetadataProvider>();

    public async Task<Result<PagedResponse<AuditTrailResponse>>> GetAuditTrails(AuditTrailRequest request)
    {
        IQueryable<AuditTrail> audits = _unitOfWork.GetRepository<AuditTrail>().GetQueryable().Include(x => x.Outcome).Include(x => x.Location);

        if (!string.IsNullOrWhiteSpace(request.ActorUserId))
        {
            audits = audits.Where(x => x.ActorUserId == request.ActorUserId);
        }

        if (!string.IsNullOrWhiteSpace(request.ActorUsername))
        {
            audits = audits.Where(x => x.ActorUsername == request.ActorUsername);
        }

        if (!string.IsNullOrWhiteSpace(request.EndpointName))
        {
            audits = audits.Where(x => x.EndpointName == request.EndpointName);
        }

        if (!string.IsNullOrWhiteSpace(request.EventName))
        {
            audits = audits.Where(x => x.EventName == request.EventName);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            audits = audits.Where(x => x.EntityType == request.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityId))
        {
            audits = audits.Where(x => x.EntityId == request.EntityId);
        }

        if (!string.IsNullOrWhiteSpace(request.Outcome))
        {
            audits = audits.Where(x => x.Outcome.Name == request.Outcome);
        }

        if (!string.IsNullOrWhiteSpace(request.CorrelationId))
        {
            audits = audits.Where(x => x.CorrelationId == request.CorrelationId);
        }

        if (!string.IsNullOrWhiteSpace(request.IpAddress))
        {
            audits = audits.Where(x => x.IpAddress == request.IpAddress);
        }

        if (request.From.HasValue)
        {
            audits = audits.Where(x => x.CreatedAt >= request.From.Value);
        }

        if (request.To.HasValue)
        {
            audits = audits.Where(x => x.CreatedAt <= request.To.Value);
        }

        PagedList<AuditTrail> page = await audits.GetPagedItems(request, x => x.Id, x => x.OrderByDescending(audit => audit.CreatedAt));
        return Result<PagedResponse<AuditTrailResponse>>.Success(_mapper.Map<PagedResponse<AuditTrailResponse>>(page));
    }

    public async Task RecordEvent(AuditEventRequest request)
    {
        AuditOutcome? outcome = await _unitOfWork.GetRepository<AuditOutcome>().GetSingleByAsync(x => x.Code == request.Outcome);
        if (outcome is null)
        {
            throw new InvalidOperationException($"Audit outcome '{request.Outcome}' was not found.");
        }

        AuditMetadata metadata = _metadataProvider.GetMetadata();
        AuditTrail audit = _mapper.Map<AuditTrail>(request);
        audit.ActorUserId ??= metadata.ActorUserId;
        audit.ActorUsername ??= metadata.ActorUsername;
        audit.OutcomeId = outcome.Id;
        audit.EndpointName = metadata.EndpointName;
        audit.HttpMethod = metadata.HttpMethod;
        audit.IpAddress = metadata.IpAddress;
        audit.UserAgent = metadata.UserAgent;
        audit.CorrelationId = metadata.CorrelationId;
        audit.CreatedAt = DateTime.UtcNow;
        audit.Location = new AuditLocation
        {
            IpCountry = metadata.IpCountry,
            IpRegion = metadata.IpRegion,
            IpCity = metadata.IpCity,
            IpLatitude = metadata.IpLatitude,
            IpLongitude = metadata.IpLongitude,
            DeviceLatitude = metadata.DeviceLatitude,
            DeviceLongitude = metadata.DeviceLongitude,
            DeviceAccuracyMeters = metadata.DeviceAccuracyMeters,
            DeviceLocationCapturedAt = metadata.DeviceLocationCapturedAt
        };
        audit.Location.AuditTrailId = audit.Id;

        await _unitOfWork.GetRepository<AuditTrail>().AddAsync(audit);
    }

    public Task RecordAuthenticationEvent(string eventName, string outcome, string description, ApplicationUser? user = null, string? attemptedUsername = null)
    {
        return RecordEvent(new AuditEventRequest
        {
            EventName = eventName,
            Outcome = outcome,
            Description = description,
            ActorUserId = user?.Id,
            ActorUsername = user?.Email ?? attemptedUsername,
            EntityType = nameof(ApplicationUser),
            EntityId = user?.Id
        });
    }
}