using Nexora.Data.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexora.Api.Extensions;
using Nexora.Models.Enums;
using Nexora.Models.Exceptions;
using Nexora.Models.Middlewares;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Xunit;

namespace Nexora.IntegrationTests.Api.Extensions;

public class ResultActionResultTests
{
    private const string CorrelationId = "response-probe";
    private const string DiagnosticMessage = "ConnectionString=secret; SELECT * FROM sensitive";

    [Theory]
    [InlineData("/result/success", HttpStatusCode.OK)]
    [InlineData("/result/created", HttpStatusCode.Created)]
    [InlineData("/result/wrapped", HttpStatusCode.OK)]
    [InlineData("/result/paged", HttpStatusCode.OK)]
    [InlineData("/result/empty", HttpStatusCode.NoContent)]
    public async Task ConvertsSuccessfulResultsWithoutDuplicateWrapping(string path, HttpStatusCode status)
    {
        await using WebApplication app = CreateApp();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync($"https://localhost{path}");
        Assert.Equal(status, response.StatusCode);

        string body = await response.Content.ReadAsStringAsync();
        if (status == HttpStatusCode.NoContent)
        {
            Assert.Empty(body);
            return;
        }

        using JsonDocument document = JsonDocument.Parse(body);
        Assert.True(document.RootElement.GetProperty("success").GetBoolean());
        JsonElement data = document.RootElement.GetProperty("data");
        if (path == "/result/paged")
        {
            Assert.Equal("value", data.GetProperty("items")[0].GetString());
            Assert.Equal(JsonValueKind.Object, data.GetProperty("metaData").ValueKind);
        }
        else
        {
            Assert.Equal("value", data.GetString());
        }

        if (status == HttpStatusCode.Created)
        {
            Assert.Equal("/resource/1", response.Headers.Location?.OriginalString);
        }
    }

    [Theory]
    [InlineData("/result/ValidationError", HttpStatusCode.BadRequest)]
    [InlineData("/result/Unauthorized", HttpStatusCode.Unauthorized)]
    [InlineData("/result/Forbidden", HttpStatusCode.Forbidden)]
    [InlineData("/result/NotFound", HttpStatusCode.NotFound)]
    [InlineData("/result/Conflict", HttpStatusCode.Conflict)]
    [InlineData("/exception/bad-request", HttpStatusCode.BadRequest)]
    [InlineData("/exception/credentials", HttpStatusCode.Unauthorized)]
    [InlineData("/exception/forbidden", HttpStatusCode.Forbidden)]
    [InlineData("/exception/missing", HttpStatusCode.NotFound)]
    [InlineData("/exception/conflict", HttpStatusCode.Conflict)]
    [InlineData("/missing-endpoint", HttpStatusCode.NotFound)]
    public async Task ReturnsProblemDetailsForFailures(string path, HttpStatusCode status)
    {
        await using WebApplication app = CreateApp();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(CorrelationIdMiddleware.HeaderName, CorrelationId);
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        using HttpResponseMessage response = await client.GetAsync($"https://localhost{path}?token=private");

        using JsonDocument document = await ReadProblemAsync(response, status, path);
        JsonElement problem = document.RootElement;
        if (path == "/result/ValidationError")
        {
            Assert.Equal("Name is required.", problem.GetProperty("errors").GetProperty("name")[0].GetString());
        }

        if (path.StartsWith("/result/", StringComparison.Ordinal))
        {
            Assert.Equal("Request rejected", problem.GetProperty("detail").GetString());
        }

        Assert.DoesNotContain(DiagnosticMessage, problem.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsesTheRequestIdentifierWhenThereIsNoActivity()
    {
        await using WebApplication app = CreateApp();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync("https://localhost/no-activity");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("fallback-request-id", document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task CancelledRequestDoesNotWriteAProblem()
    {
        await using WebApplication app = CreateApp();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync("https://localhost/aborted");
        Assert.Equal(499, (int)response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task StatusPagesPreserveExistingErrorBodies()
    {
        await using WebApplication app = CreateApp();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync("https://localhost/existing-error");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Existing response", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LogsUnexpectedExceptionsOnceWithTheSameRequestIdentifiers()
    {
        DirectoryInfo logs = Directory.CreateTempSubdirectory("nexora-response-");
        try
        {
            string? traceId;
            await using (WebApplication app = CreateApp(logs.FullName))
            {
                Assert.IsType<GlobalExceptionHandler>(Assert.Single(app.Services.GetServices<IExceptionHandler>()));
                Assert.NotNull(app.Services.GetRequiredService<IProblemDetailsService>());
                await app.StartAsync();
                using HttpClient client = app.GetTestClient();
                client.DefaultRequestHeaders.Add(CorrelationIdMiddleware.HeaderName, CorrelationId);
                using HttpResponseMessage response = await client.GetAsync("https://localhost/exception/unexpected");
                using JsonDocument document = await ReadProblemAsync(response, HttpStatusCode.InternalServerError, "/exception/unexpected");
                JsonElement problem = document.RootElement;
                Assert.Equal("An unexpected error occurred.", problem.GetProperty("detail").GetString());
                Assert.DoesNotContain(DiagnosticMessage, problem.GetRawText(), StringComparison.Ordinal);
                traceId = problem.GetProperty("traceId").GetString();
            }

            string[] lines = await File.ReadAllLinesAsync(Path.Combine(logs.FullName, "application.log"));
            string entry = Assert.Single(lines, line => line.Contains("\"level\":\"Error\"", StringComparison.Ordinal));
            using JsonDocument recorded = JsonDocument.Parse(entry);
            Assert.Equal(CorrelationId, recorded.RootElement.GetProperty("correlationId").GetString());
            Assert.Equal(traceId, recorded.RootElement.GetProperty("traceId").GetString());
            Assert.Equal(typeof(InvalidOperationException).FullName,
                recorded.RootElement.GetProperty("properties").GetProperty("ExceptionType").GetString());
            Assert.DoesNotContain(DiagnosticMessage, string.Join(Environment.NewLine, lines), StringComparison.Ordinal);
        }
        finally
        {
            logs.Delete(recursive: true);
        }
    }

    private static async Task<JsonDocument> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode status, string path)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(CorrelationId, Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName)));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement problem = document.RootElement;
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("detail").GetString()));
        Assert.True(Uri.TryCreate(problem.GetProperty("type").GetString(), UriKind.Absolute, out _));
        Assert.Equal(path, problem.GetProperty("instance").GetString());
        Assert.Equal(CorrelationId, problem.GetProperty("correlationId").GetString());
        Assert.Matches("^[a-f0-9]{32}$", problem.GetProperty("traceId").GetString()!);
        return document;
    }

    private static WebApplication CreateApp(string? logDirectory = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = Environments.Production
        });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraApi(builder.Configuration).AddNexoraData();
        if (logDirectory is null)
        {
            builder.Logging.ClearProviders();
        }
        else
        {
            builder.Configuration["Logging:File:Directory"] = logDirectory;
            builder.ConfigureLogging();
        }

        WebApplication app = builder.Build();
        app.Use(async (HttpContext context, RequestDelegate next) =>
        {
            using Activity activity = new Activity("Response verification").SetIdFormat(ActivityIdFormat.W3C).Start();
            await next(context);
        });
        app.ConfigurePipeline();

        app.MapGet("/result/success", (HttpContext context) => ExecuteAsync(context, Result<string>.Success("value")));
        app.MapGet("/result/created", (HttpContext context) => ExecuteAsync(context, Result<string>.Created("value"), "/resource/1"));
        app.MapGet("/result/wrapped", (HttpContext context) =>
            ExecuteAsync(context, Result<object>.Success(new SuccessResponse<string> { Data = "value" })));
        app.MapGet("/result/paged", (HttpContext context) => ExecuteAsync(context,
            Result<PagedResponse<string>>.Success(new PagedResponse<string> { Items = ["value"], MetaData = new MetaData() })));
        app.MapGet("/result/empty", (HttpContext context) => ExecuteAsync(context, Result<string>.NoContent()));
        app.MapGet("/result/{status}", (HttpContext context, ResultStatus status) => ExecuteAsync(context, Failure(status)));
        app.MapGet("/no-activity", async (HttpContext context) =>
        {
            Activity? previousActivity = Activity.Current;
            try
            {
                Activity.Current = null;
                context.TraceIdentifier = "fallback-request-id";
                await ExecuteAsync(context, Result<string>.NotFound("Request rejected"));
            }
            finally
            {
                Activity.Current = previousActivity;
            }
        });
        app.MapGet("/aborted", (HttpContext context) =>
        {
            context.RequestAborted = new CancellationToken(canceled: true);
            throw new OperationCanceledException(context.RequestAborted);
        });
        app.MapGet("/existing-error", () => Results.Text("Existing response", statusCode: StatusCodes.Status409Conflict));
        app.MapGet("/exception/{kind}", IResult (string kind) => throw (kind switch
        {
            "bad-request" => new BadHttpRequestException(DiagnosticMessage),
            "credentials" => new InvalidCredentialsException(DiagnosticMessage),
            "forbidden" => new ForbiddenException(DiagnosticMessage),
            "missing" => new NotFoundException(DiagnosticMessage),
            "conflict" => new ConflictException(DiagnosticMessage),
            _ => new InvalidOperationException(DiagnosticMessage)
        }));
        return app;
    }

    private static Task ExecuteAsync<T>(HttpContext context, Result<T> result, string? location = null) =>
        result.ToActionResult(context, location).ExecuteResultAsync(new ActionContext(context, context.GetRouteData(), new ActionDescriptor()));

    private static Result<string> Failure(ResultStatus status)
    {
        const string detail = "Request rejected";
        return status switch
        {
            ResultStatus.ValidationError => Result<string>.ValidationError(detail,
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] }),
            ResultStatus.Unauthorized => Result<string>.Unauthorized(detail),
            ResultStatus.Forbidden => Result<string>.Forbidden(detail),
            ResultStatus.NotFound => Result<string>.NotFound(detail),
            ResultStatus.Conflict => Result<string>.Conflict(detail),
            _ => throw new InvalidOperationException()
        };
    }
}