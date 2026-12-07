using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.DependencyInjection;
using Nexora.Data.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Data.Infrastructure.Tracking;

public class HttpCurrentUserTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DataRegistrationResolvesCurrentUserAcrossRequestStates(bool hasContext, bool authenticated)
    {
        using ServiceProvider provider = new ServiceCollection().AddNexoraData().BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        using IServiceScope otherScope = provider.CreateScope();
        IHttpContextAccessor accessor = provider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = hasContext ? new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, "request-user"),
                new Claim(ClaimTypes.Name, "Request user")
            ], authenticated ? "Tests" : null))
        } : null;

        try
        {
            ICurrentUser currentUser = scope.ServiceProvider.GetRequiredService<ICurrentUser>();
            Assert.Same(currentUser, scope.ServiceProvider.GetRequiredService<ICurrentUser>());
            Assert.NotSame(currentUser, otherScope.ServiceProvider.GetRequiredService<ICurrentUser>());
            Assert.Equal(authenticated, currentUser.IsAuthenticated);
            Assert.Equal(authenticated ? "request-user" : null, currentUser.UserId);
            Assert.Equal(authenticated ? "Request user" : null, currentUser.Username);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }
}
