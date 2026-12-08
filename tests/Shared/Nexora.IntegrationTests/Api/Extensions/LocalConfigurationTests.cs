using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Nexora.Api.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Api.Extensions;

public class LocalConfigurationTests
{
    [Theory]
    [InlineData(true, "Data Source=(localdb)\\MSSQLLocalDB;Database=NexoraDb")]
    [InlineData(false, null)]
    public void LocalEnvironmentSuppliesOnlyDevelopmentFallbacks(bool development, string? expected)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("nexora-config-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, ".env"),
                "ConnectionStrings__Nexora=Data Source=(localdb)\\MSSQLLocalDB;Database=NexoraDb\nDatabase__Host=local");
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = directory.FullName,
                EnvironmentName = development ? Environments.Development : Environments.Production
            });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:Host"] = "override" });

            builder.AddLocalEnvironment();

            Assert.Equal(expected, builder.Configuration.GetConnectionString("Nexora"));
            Assert.Equal("override", builder.Configuration["Database:Host"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}