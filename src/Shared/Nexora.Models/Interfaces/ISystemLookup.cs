namespace Nexora.Models.Interfaces;

public interface ISystemLookup
{
    string Code { get; }
    bool IsSystemDefined { get; }
}