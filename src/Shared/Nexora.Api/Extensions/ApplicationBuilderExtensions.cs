using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Nexora.Models.Interfaces;
using Nexora.Models.Middlewares;

namespace Nexora.Api.Extensions;

internal static class ApplicationBuilderExtensions
{
    internal static void ConfigurePipeline(this WebApplication app)
    {
        ForwardedHeadersOptions forwardedHeaders = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        if (forwardedHeaders.ForwardedHeaders == ForwardedHeaders.XForwardedFor && forwardedHeaders.KnownProxies.Count > 0)
        {
            app.UseForwardedHeaders();
        }

        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");

            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "Nexora API v1");
            });
        }

        app.UseHttpsRedirection();
        if (app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IAuthenticationSchemeProvider)))
        {
            app.UseAuthentication();
        }


        app.UseAuthorization();

        if (app.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IIpGeolocationService)))
        {
            app.UseMiddleware<IpGeolocationMiddleware>();
        }
    }
}