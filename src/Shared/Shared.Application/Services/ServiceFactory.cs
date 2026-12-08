using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Interfaces;

namespace Shared.Application.Services;

public sealed class ServiceFactory : IServiceFactory
{
    private readonly IServiceProvider _services;

    public ServiceFactory(IServiceProvider services)
    {
        _services = services;
    }

    public T GetService<T>() where T : class => _services.GetRequiredService<T>();
}