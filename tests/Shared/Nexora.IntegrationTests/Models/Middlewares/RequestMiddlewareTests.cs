using Nexora.Data.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexora.Api.Extensions;
using Nexora.Models.Middlewares;
using Xunit;

namespace Nexora.IntegrationTests.Models.Middlewares;

public class RequestMiddlewareTests
{
    private const string MaxLengthCorrelationId = "0123456789abcdef" + "0123456789abcdef" + "0123456789abcdef" + "0123456789abcdef";

    [Theory]
    [InlineData("client.Request_1-2", true)]
    [InlineData(null, false)]
    [InlineData("invalid value", false)]
    [InlineData(MaxLengthCorrelationId, true)]
    [InlineData(MaxLengthCorrelationId + "x", false)]
    [InlineData("café", false)]
    [InlineData("request-one,request-two", false)]
    public async Task CorrelationIsValidatedAndReturnedOnApiResponses(string? supplied, bool accepted)
    {
        await using WebApplication app = CreateApp(Environments.Production);
        app.ConfigurePipeline();
        app.MapGet("/probe", () => Results.Ok());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "https://localhost/probe");
        if (supplied is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", supplied.Split(','));
        }

        using HttpResponseMessage response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string resolved = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        if (accepted)
        {
            Assert.Equal(supplied, resolved);
        }
        else
        {
            Assert.True(Guid.TryParseExact(resolved, "N", out _));
        }

        AssertSecurityHeaders(response);
    }

    [Theory]
    [InlineData("missing", HttpStatusCode.NotFound, "no-referrer")]
    [InlineData("test-error", HttpStatusCode.InternalServerError, "same-origin")]
    public async Task ErrorResponsesReceiveDefaultsAndPreserveExplicitHeaders(string path, HttpStatusCode status, string referrerPolicy)
    {
        await using WebApplication app = CreateApp(Environments.Production);
        app.ConfigurePipeline();
        app.MapGet("/test-error", (HttpContext context) =>
        {
            context.Response.Headers["Referrer-Policy"] = "same-origin";
            return Results.StatusCode(500);
        });
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync($"https://localhost/{path}");

        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.Contains(CorrelationIdMiddleware.HeaderName));
        AssertSecurityHeaders(response, referrerPolicy);
    }

    [Fact]
    public async Task HeadersApplyBeforeHttpsRedirectionAndDevelopmentDocumentation()
    {
        await using WebApplication app = CreateApp(Environments.Development);
        app.ConfigurePipeline();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage redirect = await client.GetAsync("http://localhost/probe");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirect.StatusCode);
        Assert.Equal("https", redirect.Headers.Location?.Scheme);
        Assert.True(redirect.Headers.Contains(CorrelationIdMiddleware.HeaderName));
        AssertSecurityHeaders(redirect);

        using HttpResponseMessage swagger = await client.GetAsync("https://localhost/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
        Assert.Contains("Swagger UI", await swagger.Content.ReadAsStringAsync());
        Assert.True(swagger.Headers.Contains(CorrelationIdMiddleware.HeaderName));
        AssertSecurityHeaders(swagger);

        using HttpResponseMessage openApi = await client.GetAsync("https://localhost/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        Assert.True(openApi.Headers.Contains(CorrelationIdMiddleware.HeaderName));
        AssertSecurityHeaders(openApi);
    }

    [Fact]
    public async Task ProductionDoesNotExposeDevelopmentDocumentationOrTheTemplateEndpoint()
    {
        await using WebApplication app = CreateApp(Environments.Production);
        app.ConfigurePipeline();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();

        foreach (string route in new[] { "swagger/index.html", "openapi/v1.json", "weatherforecast" })
        {
            using HttpResponseMessage response = await client.GetAsync($"https://localhost/{route}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task DownstreamRequestAndFileLogShareCorrelationWithoutReplacingTraceIdentifiers()
    {
        DirectoryInfo logs = Directory.CreateTempSubdirectory("correlation-");
        try
        {
            const string correlationId = "client-request-123";
            const string requestId = "server-request-456";
            string? expectedTrace = null;
            await using (WebApplication app = CreateApp(Environments.Production, logs.FullName))
            {
                app.Use(async (HttpContext context, RequestDelegate next) =>
                {
                    using Activity activity = new Activity("Request verification").SetIdFormat(ActivityIdFormat.W3C).Start();
                    expectedTrace = activity.TraceId.ToHexString();
                    context.TraceIdentifier = requestId;
                    await next(context);
                });
                app.ConfigurePipeline();
                app.MapGet("/correlation-probe", (HttpContext context, ILogger<RequestMiddlewareTests> logger) =>
                {
                    logger.LogInformation("Correlation scope probe");
                    return Results.Json(new
                    {
                        CorrelationId = context.Items[CorrelationIdMiddleware.ItemName],
                        RequestId = context.TraceIdentifier,
                        TraceId = Activity.Current?.TraceId.ToHexString(),
                        ActivityTag = Activity.Current?.GetTagItem("app.correlation_id")
                    });
                });
                await app.StartAsync();
                using HttpClient client = app.GetTestClient();
                client.DefaultRequestHeaders.Add(CorrelationIdMiddleware.HeaderName, correlationId);
                using HttpResponseMessage response = await client.GetAsync("https://localhost/correlation-probe");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(correlationId, Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName)));
                using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal(correlationId, document.RootElement.GetProperty("correlationId").GetString());
                Assert.Equal(correlationId, document.RootElement.GetProperty("activityTag").GetString());
                Assert.Equal(requestId, document.RootElement.GetProperty("requestId").GetString());
                Assert.NotNull(expectedTrace);
                Assert.Equal(expectedTrace, document.RootElement.GetProperty("traceId").GetString());
            }

            string[] lines = await File.ReadAllLinesAsync(Path.Combine(logs.FullName, "application.log"));
            string probe = Assert.Single(lines, line => line.Contains("Correlation scope probe", StringComparison.Ordinal));
            using JsonDocument recorded = JsonDocument.Parse(probe);
            Assert.Equal(correlationId, recorded.RootElement.GetProperty("correlationId").GetString());
            Assert.Equal(expectedTrace, recorded.RootElement.GetProperty("traceId").GetString());
        }
        finally
        {
            logs.Delete(recursive: true);
        }
    }

    private static WebApplication CreateApp(string environment, string? logDirectory = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraApi(builder.Configuration).AddNexoraData();
        builder.Services.AddHttpsRedirection(options => options.HttpsPort = 443);
        if (logDirectory is null)
        {
            builder.Logging.ClearProviders();
        }
        else
        {
            builder.Configuration["Logging:File:Directory"] = logDirectory;
            builder.ConfigureLogging();
        }

        return builder.Build();
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response, string referrerPolicy = "no-referrer")
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(referrerPolicy, Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("frame-ancestors 'none'; object-src 'none'; base-uri 'self'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("camera=(), microphone=(), geolocation=()", Assert.Single(response.Headers.GetValues("Permissions-Policy")));
    }
}