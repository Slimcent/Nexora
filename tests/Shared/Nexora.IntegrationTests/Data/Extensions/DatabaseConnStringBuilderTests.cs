using Microsoft.Data.SqlClient;
using Nexora.Data.Extensions;
using Nexora.Models.Configurations;
using Xunit;

namespace Nexora.IntegrationTests.Data.Extensions;

public class DatabaseConnStringBuilderTests
{
    [Fact]
    public void EmptyOverridesPreserveWindowsAuthenticationAndExistingSettings()
    {
        DatabaseConfig configuration = new() { Host = " ", Name = "", Username = "", Password = "" };

        SqlConnectionStringBuilder result = new(configuration.BuildConnectionString(
            "Server=local;Database=NexoraDb;Integrated Security=true;Connect Timeout=60;MultipleActiveResultSets=true"));

        Assert.Equal("local", result.DataSource);
        Assert.Equal("NexoraDb", result.InitialCatalog);
        Assert.True(result.IntegratedSecurity);
        Assert.Equal(60, result.ConnectTimeout);
        Assert.True(result.MultipleActiveResultSets);
    }

    [Fact]
    public void ExplicitCredentialsSelectSqlPasswordAuthentication()
    {
        DatabaseConfig configuration = new() { Host = "override", Name = "NexoraDb", Username = "user", Password = "sample" };

        SqlConnectionStringBuilder result = new(configuration.BuildConnectionString(
            "Server=local;Database=other;Integrated Security=true;Encrypt=false"));

        Assert.Equal("override", result.DataSource);
        Assert.Equal("NexoraDb", result.InitialCatalog);
        Assert.False(result.IntegratedSecurity);
        Assert.Equal(SqlAuthenticationMethod.SqlPassword, result.Authentication);
        Assert.Equal("user", result.UserID);
        Assert.Equal("sample", result.Password);
    }

    [Fact]
    public void ExistingSqlCredentialsArePreservedWithoutAnOverride()
    {
        SqlConnectionStringBuilder result = new(((DatabaseConfig?)null).BuildConnectionString(
            "Server=local;Database=NexoraDb;User ID=existing;Password=sample"));

        Assert.Equal("existing", result.UserID);
        Assert.Equal("sample", result.Password);
        Assert.False(result.IntegratedSecurity);
    }

    [Theory]
    [InlineData("Password=private-sample", "SQL Server host")]
    [InlineData("Server=local;Database=NexoraDb;User ID=private-sample", "requires a username and password")]
    [InlineData("Server=local;Database=NexoraDb;private-sample=value", "not a valid SQL Server connection string")]
    public void ConfigurationErrorsOmitSensitiveInput(string connectionString, string message)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => ((DatabaseConfig?)null).BuildConnectionString(connectionString));

        Assert.Contains(message, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private-sample", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void APartialCredentialOverrideIsRejected()
    {
        DatabaseConfig configuration = new() { Password = "private-sample" };
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            configuration.BuildConnectionString("Server=local;Database=NexoraDb;Integrated Security=true"));

        Assert.Contains("must be supplied together", error.Message);
        Assert.DoesNotContain("private-sample", error.ToString(), StringComparison.Ordinal);
    }
}