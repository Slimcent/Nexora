using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Api.Controllers;
using Nexora.Api.Extensions;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Results;
using Shared.Application.Interfaces;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;

namespace Nexora.IntegrationTests.Api.Controllers;

public class AuthenticationWorkflowTests
{
    [SqlServerFact]
    public async Task LoginAuditsAttemptsAndRefreshReuseRevokesTheReplacement()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraAuthTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        await database.Database.MigrateAsync();
        try
        {
            await SeedApplicationData.EnsurePopulated(database);
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
            builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString;
            builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
            await using WebApplication app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            string userId;
            const string email = "login@example.test";
            const string password = "TestOnly!123";
            await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
            {
                UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                long userTypeId = await database.UserTypes.Where(x => x.Code == AppConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
                string roleId = await database.Roles.Where(x => x.Code == AppConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
                ApplicationUser user = new() { Email = email, UserName = email, UserTypeId = userTypeId, Active = true };
                user.UserRoles.Add(new ApplicationUserRole { RoleId = roleId });
                Assert.True((await users.CreateAsync(user, password)).Succeeded);
                userId = user.Id;
            }

            using HttpClient client = app.GetTestClient();
            using HttpResponseMessage badRequest = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "not-an-email" });
            Assert.Equal(HttpStatusCode.BadRequest, badRequest.StatusCode);
            using HttpResponseMessage invalid = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = "incorrect" });
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
            using HttpResponseMessage login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            using JsonDocument body = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            string jwt = Assert.IsType<string>(body.RootElement.GetProperty("data").GetProperty("jwtToken").GetProperty("token").GetString());
            Assert.Equal(3, jwt.Split('.').Length);
            string cookie = ReadRefreshCookie(login);

            using HttpResponseMessage firstRefresh = await Refresh(client, cookie);
            Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);
            string replacement = ReadRefreshCookie(firstRefresh);
            Assert.NotEqual(cookie, replacement);
            using HttpResponseMessage reuse = await Refresh(client, cookie);
            Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
            AssertRefreshCookieDeleted(reuse);
            using HttpResponseMessage afterReuse = await Refresh(client, replacement);
            Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);

            Assert.True(await database.AuditTrails.AnyAsync(x => x.ActorUserId == userId && x.EventName == "LoginFailed" && x.Outcome.Code == SeedingConstants.AuditOutcomes.FailedCode));
            Assert.True(await database.AuditTrails.AnyAsync(x => x.ActorUserId == userId && x.EventName == "LoginSucceeded" && x.Outcome.Code == SeedingConstants.AuditOutcomes.SuccessCode));
            Assert.Equal(2, await database.Set<RefreshToken>().CountAsync(x => x.UserId == userId && x.RevokedAt != null));

            using HttpResponseMessage newLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
            string currentCookie = ReadRefreshCookie(newLogin);
            using HttpResponseMessage separateLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.OK, separateLogin.StatusCode);
            string otherCookie = ReadRefreshCookie(separateLogin);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            using HttpRequestMessage logoutRequest = new(HttpMethod.Post, "/api/auth/logout");
            logoutRequest.Headers.Add("Cookie", currentCookie);
            using HttpResponseMessage logout = await client.SendAsync(logoutRequest);
            Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
            AssertRefreshCookieDeleted(logout);
            using HttpResponseMessage revoked = await Refresh(client, currentCookie);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);

            using HttpResponseMessage logoutAll = await client.PostAsync("/api/auth/logout-all", null);
            Assert.Equal(HttpStatusCode.OK, logoutAll.StatusCode);
            AssertRefreshCookieDeleted(logoutAll);
            using HttpResponseMessage revokedOther = await Refresh(client, otherCookie);
            Assert.Equal(HttpStatusCode.Unauthorized, revokedOther.StatusCode);
            Assert.Equal(4, await database.Set<RefreshToken>().CountAsync(x => x.UserId == userId && x.RevokedAt != null));

            using HttpResponseMessage concurrentLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.OK, concurrentLogin.StatusCode);
            string concurrentCookie = ReadRefreshCookie(concurrentLogin);
            Task<HttpResponseMessage> first = Refresh(client, concurrentCookie);
            Task<HttpResponseMessage> second = Refresh(client, concurrentCookie);
            await Task.WhenAll(first, second);
            using HttpResponseMessage firstResponse = await first;
            using HttpResponseMessage secondResponse = await second;
            Assert.Contains(HttpStatusCode.OK, new[] { firstResponse.StatusCode, secondResponse.StatusCode });
            Assert.Contains(HttpStatusCode.Unauthorized, new[] { firstResponse.StatusCode, secondResponse.StatusCode });
            Assert.Equal(6, await database.Set<RefreshToken>().CountAsync(x => x.UserId == userId && x.RevokedAt != null));
            await using AsyncServiceScope tokenScope = app.Services.CreateAsyncScope();
            IRefreshTokenService tokens = tokenScope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
            string nonexistentUserId = Guid.NewGuid().ToString();
            await Assert.ThrowsAsync<DbUpdateException>(() => tokens.CreateRefreshToken(new RefreshTokenContext { UserId = nonexistentUserId }));
            Assert.False(await database.Set<RefreshToken>().AnyAsync(x => x.UserId == nonexistentUserId));

            Assert.False((await tokens.ValidateRefreshToken("unknown")).IsSuccess);
            Assert.False((await tokens.RotateRefreshToken(new RefreshTokenRotationRequest { RefreshToken = "unknown" })).IsSuccess);
            Assert.False((await tokens.RevokeRefreshToken(new RefreshTokenRevocationRequest { RefreshToken = "unknown", Reason = "Test" })).IsSuccess);

            RefreshTokenResponse issued = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            RefreshToken original = Assert.IsType<RefreshToken>((await tokens.ValidateRefreshToken(issued.RefreshToken)).Value);
            Assert.Equal(userId, original.UserId);
            Assert.Equal(32, original.TokenHash.Length);
            RefreshTokenResponse rotated = Assert.IsType<RefreshTokenResponse>((await tokens.RotateRefreshToken(new RefreshTokenRotationRequest { RefreshToken = issued.RefreshToken })).Value);
            RefreshToken replacementRecord = Assert.IsType<RefreshToken>((await tokens.ValidateRefreshToken(rotated.RefreshToken)).Value);
            Assert.Equal(original.TokenFamilyId, replacementRecord.TokenFamilyId);
            Assert.False((await tokens.ValidateRefreshToken(issued.RefreshToken)).IsSuccess);
            Assert.False((await tokens.ValidateRefreshToken(rotated.RefreshToken)).IsSuccess);

            RefreshTokenResponse single = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            RefreshTokenResponse family = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            RefreshToken familyRecord = Assert.IsType<RefreshToken>((await tokens.ValidateRefreshToken(family.RefreshToken)).Value);
            Assert.True((await tokens.RevokeRefreshToken(new RefreshTokenRevocationRequest { RefreshToken = single.RefreshToken, Reason = "Single test" })).IsSuccess);
            Assert.False((await tokens.ValidateRefreshToken(single.RefreshToken)).IsSuccess);
            Assert.Equal("Refresh token has already been revoked.", (await tokens.RevokeRefreshToken(new RefreshTokenRevocationRequest
            {
                RefreshToken = single.RefreshToken,
                Reason = "Repeat test"
            })).Value);
            Assert.True((await tokens.ValidateRefreshToken(family.RefreshToken)).IsSuccess);
            Assert.True((await tokens.RevokeTokenFamily(familyRecord.TokenFamilyId, new TokenRevocationContext { Reason = "Family test" })).IsSuccess);
            Assert.False((await tokens.ValidateRefreshToken(family.RefreshToken)).IsSuccess);
            Assert.Equal("Token family already revoked.", (await tokens.RevokeTokenFamily(familyRecord.TokenFamilyId, new TokenRevocationContext { Reason = "Repeat test" })).Value);

            RefreshTokenResponse active = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            RefreshToken activeRecord = Assert.IsType<RefreshToken>((await tokens.ValidateRefreshToken(active.RefreshToken)).Value);
            await database.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER RejectTokenReplacement ON dbo.RefreshTokens AFTER UPDATE AS
                BEGIN
                    IF EXISTS (SELECT 1 FROM inserted WHERE ReplacedByTokenId IS NOT NULL)
                        THROW 51001, 'Test replacement failure', 1;
                END
                """);
            try
            {
                await Assert.ThrowsAsync<DbUpdateException>(() => tokens.RotateRefreshToken(new RefreshTokenRotationRequest { RefreshToken = active.RefreshToken }));
            }
            finally
            {
                await database.Database.ExecuteSqlRawAsync("DROP TRIGGER dbo.RejectTokenReplacement");
            }

            Assert.Equal(1, await database.Set<RefreshToken>().CountAsync(x => x.TokenFamilyId == activeRecord.TokenFamilyId));
            Assert.True((await tokens.ValidateRefreshToken(active.RefreshToken)).IsSuccess);
            Assert.True((await tokens.RevokeAllUserTokens(userId, new TokenRevocationContext { Reason = "User test" })).IsSuccess);
            Assert.False((await tokens.ValidateRefreshToken(active.RefreshToken)).IsSuccess);
            Assert.Equal("No active refresh tokens found.", (await tokens.RevokeAllUserTokens(userId, new TokenRevocationContext { Reason = "Repeat test" })).Value);
            Assert.False(await database.Set<RefreshToken>().AnyAsync(x => x.UserId == userId && x.RevokedAt == null));

            RefreshTokenResponse expiring = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            RefreshToken expired = Assert.IsType<RefreshToken>((await tokens.ValidateRefreshToken(expiring.RefreshToken)).Value);
            DateTimeOffset yesterday = DateTimeOffset.UtcNow.AddDays(-1);
            await database.Set<RefreshToken>().Where(x => x.Id == expired.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, yesterday.AddDays(-1)).SetProperty(x => x.ExpiresAt, yesterday));
            Assert.False((await tokens.ValidateRefreshToken(expiring.RefreshToken)).IsSuccess);

            using HttpResponseMessage expiredRefresh = await Refresh(client, $"refreshToken={expiring.RefreshToken}");
            Assert.Equal(HttpStatusCode.Unauthorized, expiredRefresh.StatusCode);
            AssertRefreshCookieDeleted(expiredRefresh);
            using HttpResponseMessage unknownRefresh = await Refresh(client, "refreshToken=unrecognized");
            Assert.Equal(HttpStatusCode.Unauthorized, unknownRefresh.StatusCode);
            AssertRefreshCookieDeleted(unknownRefresh);

            RefreshTokenResponse blocking = Assert.IsType<RefreshTokenResponse>((await tokens.CreateRefreshToken(new RefreshTokenContext { UserId = userId })).Value);
            string blockedCookie = $"refreshToken={blocking.RefreshToken}";
            await database.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LockoutEnd, DateTimeOffset.UtcNow.AddMinutes(5)));
            using HttpResponseMessage lockedRefresh = await Refresh(client, blockedCookie);
            Assert.Equal(HttpStatusCode.Unauthorized, lockedRefresh.StatusCode);
            AssertRefreshCookieDeleted(lockedRefresh);
            using HttpResponseMessage lockedLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);

            await database.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
            using HttpResponseMessage inactiveRefresh = await Refresh(client, blockedCookie);
            Assert.Equal(HttpStatusCode.Forbidden, inactiveRefresh.StatusCode);
            using HttpResponseMessage inactiveLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.Forbidden, inactiveLogin.StatusCode);

            using HttpResponseMessage missingUser = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = "missing@example.test", Password = password });
            Assert.Equal(HttpStatusCode.Unauthorized, missingUser.StatusCode);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ConfiguredFailedPasswordThresholdLocksAccountAndDeniesTokenIssuance()
    {
        using SqliteTestDatabase database = new();
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using WebApplication app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        const string email = "lockout-threshold@example.test";
        const string password = "TestOnly!123";
        string userId;
        int threshold;
        TimeSpan duration;
        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            long userTypeId = await context.UserTypes.Where(x => x.Code == AppConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
            string roleId = await context.Roles.Where(x => x.Code == AppConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
            ApplicationUser user = new() { Email = email, UserName = email, UserTypeId = userTypeId, Active = true };
            user.UserRoles.Add(new ApplicationUserRole { RoleId = roleId });
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True(user.LockoutEnabled);
            userId = user.Id;
            threshold = users.Options.Lockout.MaxFailedAccessAttempts;
            duration = users.Options.Lockout.DefaultLockoutTimeSpan;
        }

        Assert.True(threshold > 0);
        Assert.True(duration > TimeSpan.Zero);

        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage initialLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
        Assert.Equal(HttpStatusCode.OK, initialLogin.StatusCode);
        string previousCookie = ReadRefreshCookie(initialLogin);

        for (int attempt = 1; attempt <= threshold; attempt++)
        {
            DateTimeOffset submitted = DateTimeOffset.UtcNow;
            using HttpResponseMessage rejected = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = "incorrect" });
            await AssertLoginIssuedNoTokens(rejected);
            await using NexoraDbContext reader = database.CreateContext();
            ApplicationUser persisted = await reader.Users.AsNoTracking().SingleAsync(x => x.Id == userId);
            if (attempt < threshold)
            {
                Assert.Equal(attempt, persisted.AccessFailedCount);
                Assert.Null(persisted.LockoutEnd);
            }
            else
            {
                Assert.Equal(0, persisted.AccessFailedCount);
                DateTimeOffset lockoutEnd = Assert.IsType<DateTimeOffset>(persisted.LockoutEnd);
                Assert.InRange(lockoutEnd, submitted + duration, DateTimeOffset.UtcNow + duration);
            }
        }

        using HttpResponseMessage lockedLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
        await AssertLoginIssuedNoTokens(lockedLogin);
        using HttpResponseMessage lockedRefresh = await Refresh(client, previousCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, lockedRefresh.StatusCode);
        AssertRefreshCookieDeleted(lockedRefresh);
        using JsonDocument refreshBody = JsonDocument.Parse(await lockedRefresh.Content.ReadAsStringAsync());
        Assert.False(refreshBody.RootElement.TryGetProperty("data", out _));

        await using NexoraDbContext persistedState = database.CreateContext();
        Assert.Equal(threshold - 1, await persistedState.AuditTrails.CountAsync(x => x.ActorUserId == userId && x.EventName == "LoginFailed" && x.Outcome.Code == SeedingConstants.AuditOutcomes.FailedCode));
        Assert.Single(await persistedState.AuditTrails.Where(x => x.ActorUserId == userId && x.EventName == "AccountLocked" && x.Outcome.Code == SeedingConstants.AuditOutcomes.DeniedCode).ToListAsync());
        Assert.Single(await persistedState.AuditTrails.Where(x => x.ActorUserId == userId && x.EventName == "LoginRejectedLocked" && x.Outcome.Code == SeedingConstants.AuditOutcomes.DeniedCode).ToListAsync());
        Assert.Single(await persistedState.Set<RefreshToken>().Where(x => x.UserId == userId).ToListAsync());
    }

    [SqlServerFact]
    public async Task CustomerLoginSelectsEligibleMembershipAndRefreshUsesTheSwitchedOrganisation()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraAuthSelectionTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        try
        {
            await database.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(database);
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
            builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString;
            builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
            await using WebApplication app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            Organisation first = new() { Name = "First fixture organisation" };
            Organisation second = new() { Name = "Second fixture organisation" };
            OrganisationMembership owner = new() { OrganisationId = first.Id };
            OrganisationMembership member = new() { OrganisationId = second.Id, Active = false };
            database.Organisations.AddRange(first, second);
            await database.SaveChangesAsync();

            const string email = "organisation-selection@example.test";
            const string password = "TestOnly!123";
            string userId;
            await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
            {
                UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                long userTypeId = await database.UserTypes.Where(x => x.Code == AppConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
                string ownerRoleId = await database.Roles.Where(x => x.Code == AppConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
                string memberRoleId = await database.Roles.Where(x => x.Code == AppConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
                ApplicationUser user = new() { Email = email, UserName = email, UserTypeId = userTypeId };
                owner.UserId = user.Id;
                member.UserId = user.Id;
                user.OrganisationMemberships.Add(owner);
                user.OrganisationMemberships.Add(member);
                user.UserRoles.Add(new ApplicationUserRole { RoleId = ownerRoleId, OrganisationMembership = owner });
                user.UserRoles.Add(new ApplicationUserRole { RoleId = memberRoleId, OrganisationMembership = member });
                Assert.True((await users.CreateAsync(user, password)).Succeeded);
                userId = user.Id;
            }

            using HttpClient client = app.GetTestClient();
            using HttpResponseMessage login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            using JsonDocument loginBody = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            JsonElement loginData = loginBody.RootElement.GetProperty("data");
            Assert.Equal(first.Id, loginData.GetProperty("currentOrganisationId").GetString());
            string jwt = Assert.IsType<string>(loginData.GetProperty("jwtToken").GetProperty("token").GetString());
            Assert.Equal(first.Id, new JwtSecurityTokenHandler().ReadJwtToken(jwt).Claims.Single(x => x.Type == "organisation_id").Value);
            string cookie = ReadRefreshCookie(login);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            database.UserClaims.Add(new ApplicationUserClaim
            {
                UserId = userId,
                ClaimType = AppConstants.Administration.ClaimType,
                ClaimValue = "get-user-organisations"
            });
            await database.SaveChangesAsync();
            using HttpResponseMessage platformEndpoint = await client.GetAsync($"/api/organisation/get-user-organisations?userId={userId}");
            Assert.Equal(HttpStatusCode.Forbidden, platformEndpoint.StatusCode);

            using HttpResponseMessage inactive = await client.PatchAsJsonAsync("/api/organisation/select-organisation", new GetOrganisationRequest { OrganisationId = second.Id });
            Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
            await database.OrganisationMemberships.Where(x => x.Id == member.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, true));
            using HttpResponseMessage selected = await client.PatchAsJsonAsync("/api/organisation/select-organisation", new GetOrganisationRequest { OrganisationId = second.Id });
            Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
            Assert.False(selected.Headers.Contains("Set-Cookie"));
            using JsonDocument selectedBody = JsonDocument.Parse(await selected.Content.ReadAsStringAsync());
            JsonElement selectedData = selectedBody.RootElement.GetProperty("data");
            Assert.Equal(second.Id, selectedData.GetProperty("currentOrganisationId").GetString());
            Assert.Equal(AppConstants.Roles.MemberName, selectedData.GetProperty("role").GetString());

            using HttpResponseMessage refresh = await Refresh(client, cookie);
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            using JsonDocument refreshBody = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync());
            string refreshedJwt = Assert.IsType<string>(refreshBody.RootElement.GetProperty("data").GetProperty("token").GetString());
            Assert.Equal(second.Id, new JwtSecurityTokenHandler().ReadJwtToken(refreshedJwt).Claims.Single(x => x.Type == "organisation_id").Value);
            Assert.Equal(member.Id, await database.OrganisationMemberships.Where(x => x.UserId == userId && x.IsCurrent).Select(x => x.Id).SingleAsync());
            Assert.Single(await database.Set<RefreshToken>().Where(x => x.UserId == userId).Select(x => x.TokenFamilyId).Distinct().ToListAsync());
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshedJwt);
            using HttpResponseMessage organisationDetails = await client.GetAsync($"/api/organisation/get-organisation?organisationId={second.Id}");
            Assert.Equal(HttpStatusCode.OK, organisationDetails.StatusCode);
            using JsonDocument details = JsonDocument.Parse(await organisationDetails.Content.ReadAsStringAsync());
            JsonElement memberDetails = Assert.Single(details.RootElement.GetProperty("data").GetProperty("members").EnumerateArray());
            Assert.Equal(member.Id, memberDetails.GetProperty("membershipId").GetString());
            Assert.Equal(AppConstants.Roles.MemberCode, memberDetails.GetProperty("roleCode").GetString());
            using HttpResponseMessage otherOrganisation = await client.GetAsync($"/api/organisation/get-organisation?organisationId={first.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, otherOrganisation.StatusCode);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    private static async Task AssertLoginIssuedNoTokens(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(body.RootElement.TryGetProperty("data", out _));
    }

    [Fact]
    public async Task RefactoredEndpointsGenerateOpenApiAndMappingsValidate()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using WebApplication app = builder.Build();
        app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");
        app.MapControllers();
        await app.StartAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();

        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement paths = document.RootElement.GetProperty("paths");
        JsonElement select = paths.GetProperty("/api/organisation/select-organisation").GetProperty("patch");
        Assert.Equal("select-organisation", select.GetProperty("operationId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(select.GetProperty("summary").GetString()));
        Assert.False(paths.TryGetProperty("/api/menus/get-menu-items", out _));
        List<string?> operationNames = paths.EnumerateObject().SelectMany(x => x.Value.EnumerateObject())
            .Select(x => x.Value.GetProperty("operationId").GetString()).ToList();
        Assert.Equal(operationNames.Count, operationNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static void AssertRefreshCookieDeleted(HttpResponseMessage response)
    {
        IList<SetCookieHeaderValue> cookies = SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToList());
        SetCookieHeaderValue cookie = Assert.Single(cookies, x => x.Name.Value == "refreshToken");
        Assert.Equal(string.Empty, cookie.Value.Value);
        Assert.Equal(DateTimeOffset.UnixEpoch, cookie.Expires);
        Assert.Equal("/", cookie.Path.Value);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
    }

    private static string ReadRefreshCookie(HttpResponseMessage response)
    {
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), x => x.StartsWith("refreshToken=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        return cookie.Split(';')[0];
    }

    private static async Task<HttpResponseMessage> Refresh(HttpClient client, string cookie)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/auth/refresh-token");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }
}
