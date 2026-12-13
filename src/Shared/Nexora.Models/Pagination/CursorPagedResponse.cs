namespace Nexora.Models.Pagination;

public sealed class CursorPagedResponse<T>
{
    public List<T> Items { get; init; } = [];
    public string? NextCursor { get; init; }
    public bool HasNextPage => NextCursor is not null;
}