using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Interfaces;
using Shared.Application.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class IpGeolocationServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfiguredClientUsesTheProviderContract(bool success)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration["IpGeolocation:Endpoint"] = "https://provider.example/lookup";
        builder.Configuration["IpGeolocation:BearerToken"] = "test-token";
        builder.Configuration["IpGeolocation:TimeoutSeconds"] = "2";
        builder.Services.AddSharedServices(builder.Configuration);
        builder.Services.AddHttpClient(nameof(IIpGeolocationService))
            .ConfigurePrimaryHttpMessageHandler(() => new ProviderHandler(success));

        await using WebApplication app = builder.Build();
        IHttpClientFactory factory = app.Services.GetRequiredService<IHttpClientFactory>();
        using HttpClient client = factory.CreateClient(nameof(IIpGeolocationService));
        Assert.Equal(TimeSpan.FromSeconds(2), client.Timeout);
        IIpGeolocationService service = app.Services.GetRequiredService<IIpGeolocationService>();

        IpGeolocationResponse? result = await service.GetLocation("2606:4700::1111", CancellationToken.None);

        if (success)
        {
            Assert.NotNull(result);
            Assert.Equal("Country", result.Country);
            Assert.Equal(0d, result.Latitude);
        }
        else
        {
            Assert.Null(result);
        }
    }

    [Fact]
    public async Task NoServiceIsRegisteredWithoutAnEndpoint()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration["IpGeolocation:Endpoint"] = "";
        builder.Services.AddSharedServices(builder.Configuration);
        await using WebApplication app = builder.Build();

        Assert.Null(app.Services.GetService<IIpGeolocationService>());
    }

    private sealed class ProviderHandler : HttpMessageHandler
    {
        private readonly bool _success;

        public ProviderHandler(bool success)
        {
            _success = success;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://provider.example/lookup/2606%3A4700%3A%3A1111?fields=success,country,region,city,latitude,longitude",
                request.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-token", request.Headers.Authorization?.Parameter);
            string json = _success ? """{"success":true,"country":"Country","latitude":0}""" : """{"success":false}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}