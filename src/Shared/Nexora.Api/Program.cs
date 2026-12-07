using Nexora.Api.Extensions;
using Nexora.Data.DependencyInjection;
using Nexora.Models.Middlewares;

namespace Nexora.Api
{
    public class Program
    {
        public static void Main(string[] args)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.ConfigureLogging();

            // Add services to the container.
            builder.Services.AddNexoraApi();
            builder.Services.AddNexoraData();

            WebApplication app = builder.Build();
            ConfigurePipeline(app);
            app.Run();
        }

        internal static void ConfigurePipeline(WebApplication app)
        {
            app.UseMiddleware<CorrelationIdMiddleware>();
            app.UseMiddleware<SecurityHeadersMiddleware>();
            app.UseExceptionHandler();
            app.UseStatusCodePages();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();

                app.UseSwaggerUI(options =>
                {
                    options.SwaggerEndpoint("/openapi/v1.json", "Nexora API v1");
                });
            }

            app.UseHttpsRedirection();

            app.UseAuthorization();

            string[] summaries =
            {
                "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
            };

            app.MapGet("/weatherforecast", (HttpContext httpContext) =>
            {
                WeatherForecast[] forecast = Enumerable.Range(1, 5).Select(index =>
                    new WeatherForecast
                    {
                        Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                        TemperatureC = Random.Shared.Next(-20, 55),
                        Summary = summaries[Random.Shared.Next(summaries.Length)]
                    })
                    .ToArray();
                return forecast;
            })
            .WithName("GetWeatherForecast");

        }
    }
}
