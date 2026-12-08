using Nexora.Api;
using Nexora.Api.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Api.Extensions;

public class StartupExtensionsTests
{
    [Theory]
    [InlineData("--seed-reference-data", "SeedReferenceData")]
    [InlineData("--provision-initial-admin", "ProvisionInitialAdmin")]
    [InlineData("--environment=Development", "Serve")]
    public void ParseRetainsHostArguments(string argument, string expected)
    {
        (StartupCommand command, string[] arguments) = StartupExtensions.ParseStartupCommand([argument, "--urls=http://localhost:5000"]);
        Assert.Equal(expected, command.ToString());
        string[] retained = command == StartupCommand.Serve
            ? [argument, "--urls=http://localhost:5000"] : ["--urls=http://localhost:5000"];
        Assert.Equal(retained, arguments);
    }

    [Fact]
    public async Task MainRejectsBothCommandsBeforeBuildingTheHost()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Program.Main(["--seed-reference-data", "--provision-initial-admin"]));
    }
}