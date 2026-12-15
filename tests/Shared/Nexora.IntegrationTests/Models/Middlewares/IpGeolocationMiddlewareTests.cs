using Microsoft.Extensions.Configuration;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Nexora.Api.Extensions;
using Nexora.Models.Configurations;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Interfaces;
using Nexora.Models.Middlewares;
using Xunit;

namespace Nexora.IntegrationTests.Models.Middlewares;

public class IpGeolocationMiddlewareTests
{
    [Theory]
    [InlineData("POST", "8.8.8.8", "8.8.8.8")]
    [InlineData("PUT", "::ffff:8.8.8.8", "8.8.8.8")]
    [InlineData("PATCH", "2606:4700::1111", "2606:4700::1111")]
    [InlineData("DELETE", "1.1.1.1", "1.1.1.1")]
    public async Task ResolvesApiWritesAndStoresLocation(string method, string address, string expectedAddress)
    {
        using CancellationTokenSource cancellation = new();
        DefaultHttpContext context = new();
        context.Request.Method = method;
        context.Request.Path = "/api/resource";
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        context.RequestAborted = cancellation.Token;

        Lookup lookup = new((ip, token) =>
        {
            Assert.Equal(expectedAddress, ip);
            Assert.Equal(cancellation.Token, token);
            return Task.FromResult<IpGeolocationResponse?>(new IpGeolocationResponse
            {
                Country = "Country", Region = "Region", City = "City", Latitude = 0, Longitude = -10.5
            });
        });

        await RunAsync(context, lookup);

        Assert.Equal(1, lookup.Calls);
        Assert.Equal("Country", context.Items[RequestContextKeys.IpCountry]);
        Assert.Equal("Region", context.Items[RequestContextKeys.IpRegion]);
        Assert.Equal("City", context.Items[RequestContextKeys.IpCity]);
        Assert.Equal(0d, context.Items[RequestContextKeys.IpLatitude]);
        Assert.Equal(-10.5d, context.Items[RequestContextKeys.IpLongitude]);
    }

    [Theory]
    [InlineData("GET", "/api/items", "8.8.8.8")]
    [InlineData("POST", "/apiary", "8.8.8.8")]
    [InlineData("POST", "/web", "8.8.8.8")]
    [InlineData("POST", "/api", null)]
    [InlineData("POST", "/api", "0.12.0.1")]
    [InlineData("POST", "/api", "10.0.0.1")]
    [InlineData("POST", "/api", "::ffff:10.0.0.1")]
    [InlineData("POST", "/api", "100.127.0.1")]
    [InlineData("POST", "/api", "127.1.0.1")]
    [InlineData("POST", "/api", "169.254.1.2")]
    [InlineData("POST", "/api", "172.31.0.1")]
    [InlineData("POST", "/api", "192.168.0.1")]
    [InlineData("POST", "/api", "192.0.0.7")]
    [InlineData("POST", "/api", "192.0.2.1")]
    [InlineData("POST", "/api", "192.88.99.1")]
    [InlineData("POST", "/api", "198.19.0.1")]
    [InlineData("POST", "/api", "198.51.100.1")]
    [InlineData("POST", "/api", "203.0.113.1")]
    [InlineData("POST", "/api", "224.1.2.3")]
    [InlineData("POST", "/api", "255.255.255.255")]
    [InlineData("POST", "/api", "::")]
    [InlineData("POST", "/api", "::1")]
    [InlineData("POST", "/api", "64:ff9b::808:808")]
    [InlineData("POST", "/api", "100::42")]
    [InlineData("POST", "/api", "2001:2::1")]
    [InlineData("POST", "/api", "2001:db8::1")]
    [InlineData("POST", "/api", "2002:808:808::1")]
    [InlineData("POST", "/api", "3fff:fff::1")]
    [InlineData("POST", "/api", "fc00::1")]
    [InlineData("POST", "/api", "fe80::1")]
    [InlineData("POST", "/api", "ff02::1")]
    public async Task SkipsIneligibleRequests(string method, string path, string? address)
    {
        DefaultHttpContext context = new();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);
        Lookup lookup = new((_, _) => Task.FromResult<IpGeolocationResponse?>(null));

        await RunAsync(context, lookup);

        Assert.Equal(0, lookup.Calls);
        Assert.Empty(context.Items);
    }

    [Fact]
    public async Task StoresAvailableFieldsWithoutInvalidMetadata()
    {
        DefaultHttpContext context = CreateWriteContext();
        Lookup lookup = new((_, _) => Task.FromResult<IpGeolocationResponse?>(new IpGeolocationResponse
        {
            Country = "", Region = "Region", City = new string('x', 151), Latitude = null, Longitude = 181
        }));

        await RunAsync(context, lookup);

        KeyValuePair<object, object?> field = Assert.Single(context.Items);
        Assert.Equal(RequestContextKeys.IpRegion, field.Key);
        Assert.Equal("Region", field.Value);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("error")]
    [InlineData("timeout")]
    public async Task ContinuesWithoutLocationWhenLookupCannotComplete(string outcome)
    {
        DefaultHttpContext context = CreateWriteContext();
        Lookup lookup = new((_, _) => outcome switch
        {
            "error" => Task.FromException<IpGeolocationResponse?>(new HttpRequestException()),
            "timeout" => Task.FromException<IpGeolocationResponse?>(new TaskCanceledException()),
            _ => Task.FromResult<IpGeolocationResponse?>(null)
        });

        await RunAsync(context, lookup);

        Assert.Equal(1, lookup.Calls);
        Assert.Empty(context.Items);
    }

    [Fact]
    public async Task PropagatesRequestCancellationDuringLookup()
    {
        using CancellationTokenSource source = new();
        DefaultHttpContext context = CreateWriteContext();
        context.RequestAborted = source.Token;
        Lookup lookup = new((_, token) =>
        {
            source.Cancel();
            return Task.FromCanceled<IpGeolocationResponse?>(token);
        });
        IpGeolocationMiddleware middleware = new(_ => throw new InvalidOperationException("Request continued after cancellation."),
            NullLogger<IpGeolocationMiddleware>.Instance);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => middleware.InvokeAsync(context, lookup));

        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Empty(context.Items);
    }

    [Theory]
    [InlineData(true, "10.0.0.10", "9.9.9.9, 8.8.8.8", "8.8.8.8")]
    [InlineData(true, "1.1.1.1", "8.8.8.8", "1.1.1.1")]
    [InlineData(false, "127.0.0.1", "8.8.8.8", null)]
    [InlineData(false, "1.1.1.1", "8.8.8.8", "1.1.1.1")]
    public async Task UsesOnlyForwardingAcceptedByTheApiPipeline(bool configureProxy, string peer, string forwarded, string? expected)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = Environments.Production
        });
        builder.WebHost.UseTestServer();
        if (configureProxy)
        {
            builder.Configuration["ForwardedHeaders:KnownProxies:0"] = "10.0.0.10";
        }

        string? lookedUp = null;
        Lookup lookup = new((address, _) =>
        {
            lookedUp = address;
            return Task.FromResult<IpGeolocationResponse?>(null);
        });
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddSingleton<IIpGeolocationService>(lookup);
        await using WebApplication app = builder.Build();
        app.ConfigurePipeline();
        app.MapPost("/api/probe", () => Results.NoContent());
        await app.StartAsync();

        HttpContext response = await app.GetTestServer().SendAsync(context =>
        {
            context.Request.Scheme = "https";
            context.Request.Method = "POST";
            context.Request.Path = "/api/probe";
            context.Request.Headers["X-Forwarded-For"] = forwarded;
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        });

        Assert.Equal(StatusCodes.Status204NoContent, response.Response.StatusCode);
        Assert.Equal(expected, lookedUp);
        Assert.Equal(expected is null ? 0 : 1, lookup.Calls);
    }

    private static DefaultHttpContext CreateWriteContext()
    {
        DefaultHttpContext context = new();
        context.Request.Method = "POST";
        context.Request.Path = "/api";
        context.Connection.RemoteIpAddress = IPAddress.Parse("8.8.8.8");
        return context;
    }

    private static async Task RunAsync(HttpContext context, Lookup lookup)
    {
        int calls = 0;
        IpGeolocationMiddleware middleware = new(_ =>
        {
            calls++;
            return Task.CompletedTask;
        }, NullLogger<IpGeolocationMiddleware>.Instance);

        await middleware.InvokeAsync(context, lookup);

        Assert.Equal(1, calls);
    }

    private sealed class Lookup : IIpGeolocationService
    {
        private readonly Func<string, CancellationToken, Task<IpGeolocationResponse?>> _resolve;

        public Lookup(Func<string, CancellationToken, Task<IpGeolocationResponse?>> resolve)
        {
            _resolve = resolve;
        }

        public int Calls { get; private set; }

        public Task<IpGeolocationResponse?> GetLocation(string ipAddress, CancellationToken cancellationToken)
        {
            Calls++;
            return _resolve(ipAddress, cancellationToken);
        }
    }
}