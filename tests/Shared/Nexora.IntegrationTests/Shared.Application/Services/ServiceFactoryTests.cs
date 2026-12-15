using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Extensions;
using Nexora.Caching.Interfaces;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.Interfaces;
using Nexora.Models.Entities.Identity;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Shared.Application.Services;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class ServiceFactoryTests
{
    [Fact]
    public void ApiRegistersOneFactoryAndResolvesServicesFromItsOwnScope()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(JwtTestConfiguration.Values()).AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Nexora"] = "Server=localhost;Database=NexoraModelTest;Integrated Security=true"
        }).Build();
        IServiceCollection services = new ServiceCollection()
            .AddSingleton(configuration)
            .AddLogging()
            .AddNexoraApi(configuration)
            .AddNexoraData();

        ServiceDescriptor registration = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IServiceFactory));
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
        Assert.Equal(typeof(ServiceFactory), registration.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IRoleClaimService)).Lifetime);

        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        IServiceFactory factory = first.ServiceProvider.GetRequiredService<IServiceFactory>();
        IServiceFactory otherFactory = second.ServiceProvider.GetRequiredService<IServiceFactory>();
        Assert.Same(factory, first.ServiceProvider.GetRequiredService<IServiceFactory>());
        Assert.NotSame(factory, otherFactory);
        Assert.Same(first.ServiceProvider.GetRequiredService<IRoleClaimService>(), factory.GetService<IRoleClaimService>());
        Assert.NotSame(factory.GetService<IRoleClaimService>(), otherFactory.GetService<IRoleClaimService>());
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ICacheService)).Lifetime);
        Assert.Same(provider.GetRequiredService<ICacheService>(), factory.GetService<ICacheService>());
        Assert.Same(factory.GetService<ICacheService>(), otherFactory.GetService<ICacheService>());
        Assert.Same(first.ServiceProvider, factory.GetService<IServiceProvider>());
        Assert.Same(first.ServiceProvider.GetRequiredService<NexoraDbContext>(), factory.GetService<NexoraDbContext>());
        Assert.Same(factory.GetService<NexoraDbContext>(), factory.GetService<NexoraDbContext>());
        Assert.NotSame(factory.GetService<NexoraDbContext>(), otherFactory.GetService<NexoraDbContext>());
        Assert.Same(first.ServiceProvider.GetRequiredService<IUnitOfWork>(), factory.GetService<IUnitOfWork>());
        Assert.Same(first.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), factory.GetService<UserManager<ApplicationUser>>());
        Assert.Same(first.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(), factory.GetService<RoleManager<ApplicationRole>>());
    }

    [Fact]
    public void MissingServiceThrowsTheContainerException()
    {
        IServiceCollection services = new ServiceCollection().AddSharedServices(new ConfigurationBuilder().Build());
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        IServiceFactory factory = scope.ServiceProvider.GetRequiredService<IServiceFactory>();

        InvalidOperationException expected = Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<Uri>());
        InvalidOperationException actual = Assert.Throws<InvalidOperationException>(() => factory.GetService<Uri>());

        Assert.Equal(expected.Message, actual.Message);
    }
}