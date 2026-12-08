using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.Interfaces;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Payments;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;
using Nexora.Models.Middlewares;
using Xunit;

namespace Nexora.IntegrationTests.Data.Infrastructure.Auditing;

public class AutomaticAuditingTests
{
    [Fact]
    public void TrackingAndAuditingAreIndependentAndAuditModelsAreExcluded()
    {
        Assert.True(typeof(IAuditable).IsAssignableFrom(typeof(ApplicationUserRole)));
        Assert.True(typeof(IAuditable).IsAssignableFrom(typeof(OrganisationUserPermission)));
        Assert.True(typeof(IAuditable).IsAssignableFrom(typeof(RefreshToken)));
        Assert.False(typeof(ITracker).IsAssignableFrom(typeof(RefreshToken)));
        Assert.True(typeof(ITracker).IsAssignableFrom(typeof(OrganisationQrUsage)));
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(OrganisationQrUsage)));
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(AuditTrail)));
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(AuditLocation)));
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(AuditOutcome)));

        using SqliteTestDatabase database = new();
        using NexoraDbContext context = database.CreateContext();
        UserType trackedOnly = new() { Id = 99, Code = "IMPORT", Name = "Import", CreatedAt = DateTime.UnixEpoch };
        context.Add(trackedOnly);
        context.Add(new AuditTrail { OutcomeId = 1, EventName = "Manual", CreatedAt = DateTime.UtcNow });
        Assert.Equal(2, context.SaveChanges());
        Assert.NotEqual(DateTime.UnixEpoch, trackedOnly.CreatedAt);
        Assert.Equal("Manual", Assert.Single(context.AuditTrails).EventName);
    }

    [Fact]
    public async Task RecordsCreatesUpdatesAndDeletesWithOnlyChangedProperties()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Organisation organisation = new() { Name = "Before", Description = "Stable" };
        context.Add(organisation);

        Assert.Equal(1, await context.SaveChangesAsync(acceptAllChangesOnSuccess: false));
        Assert.Equal(EntityState.Added, context.Entry(organisation).State);
        context.ChangeTracker.AcceptAllChanges();
        Assert.Equal(0, await context.SaveChangesAsync());

        organisation.Name = "After";
        Assert.Equal(1, await context.SaveChangesAsync());
        context.Remove(organisation);
        Assert.Equal(1, context.SaveChanges());

        AuditTrail[] audits = await context.AuditTrails.Include(audit => audit.Outcome)
            .Where(audit => audit.EntityId == organisation.Id).ToArrayAsync();
        Assert.Equal(3, audits.Length);
        Assert.All(audits, audit =>
        {
            Assert.Equal(nameof(Organisation), audit.EntityType);
            Assert.Equal("Success", audit.Outcome.Name);
            Assert.Null(audit.ActorUserId);
            Assert.Null(audit.CorrelationId);
        });

        AuditTrail created = Assert.Single(audits, audit => audit.EventName == "Created");
        Assert.Equal($"Organisation {organisation.Id} was created by the system.", created.Description);
        Assert.Null(created.OldValues);
        Assert.Equal("Before", ReadOnlyProperty(created.NewValues!, "Name", verifyOnlyProperty: false));

        AuditTrail updated = Assert.Single(audits, audit => audit.EventName == "Updated");
        Assert.Equal("Before", ReadOnlyProperty(updated.OldValues!, "Name"));
        Assert.Equal("After", ReadOnlyProperty(updated.NewValues!, "Name"));

        AuditTrail deleted = Assert.Single(audits, audit => audit.EventName == "Deleted");
        Assert.Null(deleted.NewValues);
        Assert.Equal("After", ReadOnlyProperty(deleted.OldValues!, "Name", verifyOnlyProperty: false));
        Assert.Empty(context.AuditLocations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DetachedChangesUsePersistedOriginalValues(bool resetState)
    {
        using SqliteTestDatabase database = new();
        string id;
        await using (NexoraDbContext seed = database.CreateContext())
        {
            Organisation existing = new() { Name = "Persisted", Description = null };
            seed.Add(existing);
            await seed.SaveChangesAsync();
            id = existing.Id;
        }

        await using NexoraDbContext context = database.CreateContext();
        Organisation detached = new() { Id = id, Name = "Replacement", Description = "New description" };
        if (resetState)
        {
            context.Update(detached).State = EntityState.Unchanged;
        }

        context.Update(detached);
        await context.SaveChangesAsync();

        AuditTrail update = await context.AuditTrails.SingleAsync(audit => audit.EventName == "Updated");
        using JsonDocument original = JsonDocument.Parse(update.OldValues!);
        Assert.Equal("Persisted", original.RootElement.GetProperty("Name").GetString());
        Assert.Equal(JsonValueKind.Null, original.RootElement.GetProperty("Description").ValueKind);
        Assert.False(original.RootElement.TryGetProperty("Active", out _));
    }

    [Fact]
    public async Task PartialDetachedUpdateDoesNotValidateTheUnloadedProperties()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Organisation original = new() { Name = "Original", Description = "Original description" };
        context.Add(original);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Organisation partial = new() { Id = original.Id, Name = "Replacement" };
        context.Attach(partial).Property(organisation => organisation.Name).IsModified = true;
        await context.SaveChangesAsync();
        partial.Description = "Replacement description";
        await context.SaveChangesAsync();

        AuditTrail audit = await context.AuditTrails.SingleAsync(row =>
            row.EventName == "Updated" && row.NewValues!.Contains("Replacement description"));
        Assert.Equal("Original description", ReadOnlyProperty(audit.OldValues!, nameof(Organisation.Description)));
    }

    [Fact]
    public async Task ResolvesTemporaryKeysAndRedactsSensitiveValues()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser user = new()
        {
            UserTypeId = 2,
            PasswordHash = "password-hash",
            Email = "private@example.test",
            PhoneNumber = "123456789",
            UserName = "private-user",
            FirstName = "Private",
            LastName = "Person",
            SecurityStamp = "security-stamp"
        };
        ApplicationUserClaim claim = new() { User = user, ClaimType = "permission", ClaimValue = "private-claim" };
        context.Add(claim);
        Assert.True(context.Entry(claim).Property(value => value.Id).IsTemporary);

        Assert.Equal(2, await context.SaveChangesAsync());
        Assert.True(claim.Id > 0);
        AuditTrail claimAudit = await context.AuditTrails.SingleAsync(audit => audit.EntityType == nameof(ApplicationUserClaim));
        Assert.Equal(claim.Id.ToString(CultureInfo.InvariantCulture), claimAudit.EntityId);
        Assert.DoesNotContain("private-claim", claimAudit.NewValues!, StringComparison.Ordinal);

        AuditTrail userAudit = await context.AuditTrails.SingleAsync(audit => audit.EntityType == nameof(ApplicationUser));
        using JsonDocument values = JsonDocument.Parse(userAudit.NewValues!);
        foreach (string excluded in new[] { "PasswordHash", "Email", "PhoneNumber", "UserName", "FirstName", "LastName", "SecurityStamp", "CreatedAt" })
        {
            Assert.False(values.RootElement.TryGetProperty(excluded, out _));
        }

        Assert.Equal(2, values.RootElement.GetProperty("UserTypeId").GetInt64());

        user.PasswordHash = "updated-secret";
        await context.SaveChangesAsync();
        AuditTrail secretChange = await context.AuditTrails.SingleAsync(audit => audit.EventName == "Updated");
        Assert.Null(secretChange.OldValues);
        Assert.Null(secretChange.NewValues);

        user.SecurityStamp = "rotated-stamp";
        await context.SaveChangesAsync();
        Assert.Equal(1, await context.AuditTrails.CountAsync(audit => audit.EventName == "Updated"));
    }

    [Fact]
    public async Task QrAuditOmitsDestinationUrlsAndPublicCodes()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        QrCode qrCode = new()
        {
            Organisation = new Organisation { Name = "Organisation" },
            Type = await context.QrCodeTypes.SingleAsync(type => type.Code == SeedingConstants.QrCodeTypes.DynamicCode),
            Name = "Before",
            WebsiteUrl = "https://example.test/?token=original",
            PublicCode = "old-code"
        };
        context.QrCodes.Add(qrCode);
        await context.SaveChangesAsync();

        qrCode.Name = "After";
        qrCode.WebsiteUrl = "https://example.test/?token=replacement";
        qrCode.PublicCode = "new-code";
        await context.SaveChangesAsync();

        AuditTrail update = await context.AuditTrails.SingleAsync(audit => audit.EntityId == qrCode.Id && audit.EventName == "Updated");
        Assert.Equal("Before", ReadOnlyProperty(update.OldValues!, nameof(QrCode.Name)));
        Assert.Equal("After", ReadOnlyProperty(update.NewValues!, nameof(QrCode.Name)));
    }

    [Fact]
    public async Task RefreshTokenUpdateAuditsExpiryWithoutTokenValues()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        DateTimeOffset issuedAt = DateTimeOffset.UnixEpoch;
        DateTimeOffset originalExpiry = issuedAt.AddHours(1);
        RefreshToken token = new()
        {
            User = new ApplicationUser { UserTypeId = 2 },
            TokenFamilyId = Guid.NewGuid().ToString(),
            TokenHash = new byte[32],
            CreatedAt = issuedAt,
            ExpiresAt = originalExpiry
        };
        context.RefreshTokens.Add(token);
        await context.SaveChangesAsync();

        token.TokenHash = Enumerable.Repeat((byte)1, 32).ToArray();
        token.ExpiresAt = originalExpiry.AddHours(1);
        await context.SaveChangesAsync();

        AuditTrail update = await context.AuditTrails.SingleAsync(audit => audit.EntityId == token.Id && audit.EventName == "Updated");
        using JsonDocument oldValues = JsonDocument.Parse(update.OldValues!);
        using JsonDocument newValues = JsonDocument.Parse(update.NewValues!);
        JsonProperty oldProperty = Assert.Single(oldValues.RootElement.EnumerateObject());
        JsonProperty newProperty = Assert.Single(newValues.RootElement.EnumerateObject());
        Assert.Equal(nameof(RefreshToken.ExpiresAt), oldProperty.Name);
        Assert.Equal(nameof(RefreshToken.ExpiresAt), newProperty.Name);
        Assert.Equal(originalExpiry, oldProperty.Value.GetDateTimeOffset());
        Assert.Equal(token.ExpiresAt, newProperty.Value.GetDateTimeOffset());
    }

    [Fact]
    public async Task PaymentAuditRecordsAmountChangesWithoutProviderReferences()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Payment payment = new()
        {
            Invoice = new Invoice
            {
                Subscription = new Subscription
                {
                    Organisation = new Organisation { Name = "Organisation" },
                    Plan = new Plan { Code = "plan", Name = "Plan" },
                    SubscriptionStatusId = 1
                },
                InvoiceStatusId = 1,
                Number = "invoice-1",
                CurrencyCode = "GBP"
            },
            PaymentStatusId = 1,
            Amount = 10,
            CurrencyCode = "GBP",
            Provider = "Provider",
            ProviderReference = "private-provider-reference"
        };
        context.Payments.Add(payment);
        await context.SaveChangesAsync();

        payment.Amount = 20;
        payment.ProviderReference = "new-private-reference";
        await context.SaveChangesAsync();

        AuditTrail[] audits = await context.AuditTrails
            .Where(audit => audit.EntityType == nameof(Payment) && audit.EntityId == payment.Id)
            .ToArrayAsync();
        AuditTrail created = Assert.Single(audits, audit => audit.EventName == "Created");
        AuditTrail updated = Assert.Single(audits, audit => audit.EventName == "Updated");
        using JsonDocument createdValues = JsonDocument.Parse(created.NewValues!);
        using JsonDocument previousValues = JsonDocument.Parse(updated.OldValues!);
        using JsonDocument currentValues = JsonDocument.Parse(updated.NewValues!);

        Assert.False(createdValues.RootElement.TryGetProperty("ProviderReference", out _));
        JsonProperty previousAmount = Assert.Single(previousValues.RootElement.EnumerateObject());
        JsonProperty currentAmount = Assert.Single(currentValues.RootElement.EnumerateObject());
        Assert.Equal("Amount", previousAmount.Name);
        Assert.Equal("Amount", currentAmount.Name);
        Assert.Equal(10m, previousAmount.Value.GetDecimal());
        Assert.Equal(20m, currentAmount.Value.GetDecimal());
    }

    [Theory]
    [InlineData("2026-11-01T10:00:00+01:00", true)]
    [InlineData("10:00", false)]
    public async Task RecordsActorRequestAndSeparateLocationSources(string capturedAt, bool includesDate)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddNexoraData();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IHttpContextAccessor accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        DefaultHttpContext request = new();
        request.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "actor-id"), new Claim(ClaimTypes.Name, "auditor")], "test"));
        request.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EndpointNameMetadata("CreateOrganisation")), "display"));
        request.Request.Method = HttpMethods.Post;
        request.Request.Headers.UserAgent = "Test agent";
        request.Request.Headers["X-Device-Latitude"] = "51.5";
        request.Request.Headers["X-Device-Longitude"] = "-0.12";
        request.Request.Headers["X-Device-Accuracy"] = "5";
        request.Request.Headers["X-Device-Location-Captured-At"] = capturedAt;
        request.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:8.8.8.8");
        request.Items[CorrelationIdMiddleware.ItemName] = "resolved-request-id";
        request.Items[RequestContextKeys.IpCountry] = "Country";
        request.Items[RequestContextKeys.IpRegion] = "Region";
        request.Items[RequestContextKeys.IpCity] = "City";
        request.Items[RequestContextKeys.IpLatitude] = 0d;

        accessor.HttpContext = request;
        try
        {
            using SqliteTestDatabase database = new();
            await using NexoraDbContext context = database.CreateContextWithAuditMetadata(
                scope.ServiceProvider.GetRequiredService<IAuditMetadataProvider>(),
                scope.ServiceProvider.GetRequiredService<ICurrentUser>());
            Organisation organisation = new() { Name = "Created from API" };
            context.Add(organisation);
            await context.SaveChangesAsync();

            AuditTrail audit = await context.AuditTrails.Include(value => value.Location).SingleAsync();
            Assert.Equal("actor-id", audit.ActorUserId);
            Assert.Equal(audit.ActorUserId, organisation.CreatedBy);
            Assert.Equal("auditor", audit.ActorUsername);
            Assert.EndsWith("by auditor.", audit.Description);
            Assert.Equal("CreateOrganisation", audit.EndpointName);
            Assert.Equal(HttpMethods.Post, audit.HttpMethod);
            Assert.Equal("Test agent", audit.UserAgent);
            Assert.Equal("8.8.8.8", audit.IpAddress);
            Assert.Equal("resolved-request-id", audit.CorrelationId);
            Assert.NotNull(audit.Location);
            Assert.Equal("Country", audit.Location.IpCountry);
            Assert.Equal("Region", audit.Location.IpRegion);
            Assert.Equal("City", audit.Location.IpCity);
            Assert.Equal(0d, audit.Location.IpLatitude);
            Assert.Null(audit.Location.IpLongitude);
            Assert.Equal(51.5, audit.Location.DeviceLatitude);
            Assert.Equal(-0.12, audit.Location.DeviceLongitude);
            Assert.Equal(5d, audit.Location.DeviceAccuracyMeters);
            Assert.Equal(includesDate ? new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc) : null,
                audit.Location.DeviceLocationCapturedAt);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    private static string? ReadOnlyProperty(string json, string property, bool verifyOnlyProperty = true)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        if (verifyOnlyProperty)
        {
            Assert.Single(document.RootElement.EnumerateObject());
        }

        return document.RootElement.GetProperty(property).GetString();
    }
}