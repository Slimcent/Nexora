using Microsoft.AspNetCore.Identity;
using Shared.Application.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Extensions;

public class AuthExtensionTests
{
    [Fact]
    public void RandomPasswordMeetsIdentityCharacterRequirements()
    {
        string password = AuthExtension.GenerateRandomPassword(new PasswordOptions { RequiredLength = 14, RequiredUniqueChars = 12 });
        Assert.True(password.Length >= 14);
        Assert.True(password.Distinct().Count() >= 12);
        Assert.Contains(password, char.IsUpper);
        Assert.Contains(password, char.IsLower);
        Assert.Contains(password, char.IsDigit);
        Assert.Contains(password, x => !char.IsLetterOrDigit(x));
    }
}