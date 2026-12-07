namespace Nexora.Data.Interfaces;

public interface ICurrentUser
{
    string? UserId { get; }
    string? Username { get; }
    bool IsAuthenticated { get; }
}
