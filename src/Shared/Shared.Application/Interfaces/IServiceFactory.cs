namespace Shared.Application.Interfaces;

public interface IServiceFactory
{
    T GetService<T>() where T : class;
}