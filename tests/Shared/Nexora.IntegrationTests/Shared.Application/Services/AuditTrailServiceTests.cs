using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.Infrastructure.Auditing;
using Nexora.Data.Interfaces;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Xunit;
using Work = Nexora.Data.UnitOfWork.UnitOfWork;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class AuditTrailServiceTests
{
    [Fact]
    public async Task RecordsAuthenticationMetadataAndReturnsFilteredPage()
    {
        using SqliteTestDatabase database = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSharedServices(new ConfigurationBuilder().Build());
        services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        services.AddScoped<IUnitOfWork, Work>();
        services.AddScoped<IAuditMetadataProvider, TestMetadataProvider>();
        await using ServiceProvider provider = services.BuildServiceProvider();

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            IAuditTrailService audits = scope.ServiceProvider.GetRequiredService<IAuditTrailService>();
            await audits.RecordAuthenticationEvent("LoginFailed", SeedingConstants.AuditOutcomes.FailedCode, "Invalid credentials.", attemptedUsername: "test@example.test");
            await audits.RecordEvent(new AuditEventRequest { Outcome = SeedingConstants.AuditOutcomes.SuccessCode, EventName = "ManualEvent", ActorUsername = "explicit@example.test" });
            await Assert.ThrowsAsync<InvalidOperationException>(() => audits.RecordEvent(new AuditEventRequest { Outcome = "MISSING" }));
        }

        await using AsyncServiceScope readScope = provider.CreateAsyncScope();
        NexoraDbContext reader = readScope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        AuditTrail audit = await reader.AuditTrails.Include(x => x.Outcome).Include(x => x.Location).SingleAsync(x => x.EventName == "LoginFailed");
        Assert.Equal("test@example.test", audit.ActorUsername);
        Assert.Equal("login", audit.EndpointName);
        Assert.Equal("POST", audit.HttpMethod);
        Assert.Equal("request-123", audit.CorrelationId);
        Assert.Equal(SeedingConstants.AuditOutcomes.FailedCode, audit.Outcome.Code);
        Assert.Equal("Berlin", Assert.IsType<AuditLocation>(audit.Location).IpCity);

        AuditTrail manual = await reader.AuditTrails.Include(x => x.Outcome).SingleAsync(x => x.EventName == "ManualEvent");
        Assert.Equal("explicit@example.test", manual.ActorUsername);
        Assert.Equal(SeedingConstants.AuditOutcomes.SuccessCode, manual.Outcome.Code);
        Assert.Equal("request-123", manual.CorrelationId);

        IAuditTrailService auditReader = readScope.ServiceProvider.GetRequiredService<IAuditTrailService>();
        Result<PagedResponse<AuditTrailResponse>> result = await auditReader.GetAuditTrails(new AuditTrailRequest
        {
            ActorUsername = "test@example.test",
            Outcome = audit.Outcome.Name,
            CorrelationId = "request-123",
            PageSize = 1
        });

        Assert.True(result.IsSuccess);
        PagedResponse<AuditTrailResponse> page = Assert.IsType<PagedResponse<AuditTrailResponse>>(result.Value);
        Assert.Equal(1, Assert.IsType<MetaData>(page.MetaData).TotalCount);
        Assert.Equal("Berlin", Assert.Single(page.Items!).Location?.IpCity);

        Result<PagedResponse<AuditTrailResponse>> noMatches = await auditReader.GetAuditTrails(new AuditTrailRequest { CorrelationId = "unknown" });
        Assert.True(noMatches.IsSuccess);
        PagedResponse<AuditTrailResponse> emptyPage = Assert.IsType<PagedResponse<AuditTrailResponse>>(noMatches.Value);
        Assert.Empty(emptyPage.Items!);
        Assert.Equal(0, Assert.IsType<MetaData>(emptyPage.MetaData).TotalCount);
    }

    [Fact]
    public void MetadataAccessorsReadTheExistingSnapshot()
    {
        IAuditMetadataProvider provider = new TestMetadataProvider();
        AuditMetadata expected = provider.GetMetadata();
        Assert.Equal(expected.ActorUserId, provider.GetActorUserId());
        Assert.Equal(expected.ActorUsername, provider.GetActorUsername());
        Assert.Equal(expected.EndpointName, provider.GetEndpointName());
        Assert.Equal(expected.HttpMethod, provider.GetHttpMethod());
        Assert.Equal(expected.IpAddress, provider.GetIpAddress());
        Assert.Equal(expected.UserAgent, provider.GetUserAgent());
        Assert.Equal(expected.CorrelationId, provider.GetCorrelationId());
        Assert.Equal(expected.IpCountry, provider.GetIpCountry());
        Assert.Equal(expected.IpRegion, provider.GetIpRegion());
        Assert.Equal(expected.IpCity, provider.GetIpCity());
        Assert.Equal(expected.IpLatitude, provider.GetIpLatitude());
        Assert.Equal(expected.IpLongitude, provider.GetIpLongitude());
        Assert.Equal(expected.DeviceLatitude, provider.GetDeviceLatitude());
        Assert.Equal(expected.DeviceLongitude, provider.GetDeviceLongitude());
        Assert.Equal(expected.DeviceAccuracyMeters, provider.GetDeviceAccuracyMeters());
        Assert.Equal(expected.DeviceLocationCapturedAt, provider.GetDeviceLocationCapturedAt());
    }

    private sealed class TestMetadataProvider : IAuditMetadataProvider
    {
        public AuditMetadata GetMetadata()
        {
            return new AuditMetadata
            {
                ActorUserId = "actor-id",
                ActorUsername = "actor@example.test",
                EndpointName = "login",
                HttpMethod = "POST",
                CorrelationId = "request-123",
                IpAddress = "192.0.2.1",
                UserAgent = "Test browser",
                IpCountry = "DE",
                IpRegion = "Berlin region",
                IpCity = "Berlin",
                IpLatitude = 52.52,
                IpLongitude = 13.405,
                DeviceLatitude = 52.51,
                DeviceLongitude = 13.39,
                DeviceAccuracyMeters = 20,
                DeviceLocationCapturedAt = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc)
            };
        }
    }
}