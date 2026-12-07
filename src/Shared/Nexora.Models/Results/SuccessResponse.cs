namespace Nexora.Models.Results;

public sealed class SuccessResponse<T>
{
    public bool Success => true;
    public T? Data { get; init; }
}
