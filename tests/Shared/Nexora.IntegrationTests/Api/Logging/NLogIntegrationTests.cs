using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexora.Api.Extensions;
using NLog.Config;
using NLog.Extensions.Logging;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Xunit;

namespace Nexora.IntegrationTests.Api.Logging;

public class NLogIntegrationTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task HostUsesOneProviderAndWritesFilteredStructuredEvents(string environment, bool debugEnabled)
    {
        DirectoryInfo logs = Directory.CreateTempSubdirectory("logging-");
        try
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
                EnvironmentName = environment
            });
            builder.Configuration["Logging:File:Directory"] = logs.FullName;
            builder.ConfigureLogging();

            string traceId;
            await using (WebApplication app = builder.Build())
            {
                NLogLoggerProvider provider = Assert.IsType<NLogLoggerProvider>(Assert.Single(app.Services.GetServices<ILoggerProvider>()));
                Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "Logging", "nlog.config")));
                XmlLoggingConfiguration configuration = Assert.IsType<XmlLoggingConfiguration>(provider.LogFactory.Configuration);
                Assert.IsType<ConsoleTarget>(configuration.FindTargetByName("console"));
                AsyncTargetWrapper wrapper = Assert.IsType<AsyncTargetWrapper>(configuration.FindTargetByName("asyncFile"));
                FileTarget file = Assert.IsType<FileTarget>(wrapper.WrappedTarget);
                Assert.Equal("Day", file.ArchiveEvery.ToString());
                Assert.Equal(10 * 1024 * 1024, file.ArchiveAboveSize);
                Assert.Equal(14, file.MaxArchiveDays);
                Assert.Equal(20, file.MaxArchiveFiles);

                ILogger<NLogIntegrationTests> logger = app.Services.GetRequiredService<ILogger<NLogIntegrationTests>>();
                ILogger framework = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.AspNetCore.Test");
                ILogger commands = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");
                Assert.Equal(debugEnabled, logger.IsEnabled(LogLevel.Debug));
                Assert.False(framework.IsEnabled(LogLevel.Information));
                Assert.False(commands.IsEnabled(LogLevel.Error));

                using Activity activity = new Activity("Logging verification").SetIdFormat(ActivityIdFormat.W3C).Start();
                traceId = activity.TraceId.ToHexString();
                using IDisposable? scope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = "test-correlation", ["Operation"] = "verification" });
                logger.LogDebug("Environment probe");
                framework.LogInformation("Filtered framework probe");
                logger.LogError(new InvalidOperationException("Synthetic failure"), "Recorded {ItemCount} items", 3);
            }

            string[] rows = await File.ReadAllLinesAsync(Path.Combine(logs.FullName, "application.log"));
            Assert.Equal(debugEnabled ? 2 : 1, rows.Length);
            using JsonDocument document = JsonDocument.Parse(rows[^1]);
            JsonElement entry = document.RootElement;
            Assert.Equal(TimeSpan.Zero, entry.GetProperty("timestamp").GetDateTimeOffset().Offset);
            Assert.Equal("Error", entry.GetProperty("level").GetString());
            Assert.Equal(typeof(NLogIntegrationTests).FullName, entry.GetProperty("logger").GetString());
            Assert.Equal("Recorded 3 items", entry.GetProperty("message").GetString());
            Assert.Contains("Synthetic failure", entry.GetProperty("exception").GetString());
            Assert.Equal(3, entry.GetProperty("properties").GetProperty("ItemCount").GetInt32());
            Assert.Equal("verification", entry.GetProperty("scope").GetProperty("Operation").GetString());
            Assert.Equal("test-correlation", entry.GetProperty("correlationId").GetString());
            Assert.Equal(traceId, entry.GetProperty("traceId").GetString());
        }
        finally
        {
            logs.Delete(recursive: true);
        }
    }
}
