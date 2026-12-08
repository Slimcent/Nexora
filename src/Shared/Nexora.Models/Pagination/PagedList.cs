using Nexora.Models.Constants;

namespace Nexora.Models.Pagination;

public class PagedList<T> : List<T>
{
    public PagedList(List<T> items, long count, int pageNumber, int pageSize) : base(items)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, AppConstants.Pagination.FirstPage);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, AppConstants.Pagination.MinPageSize);

        MetaData = new MetaData
        {
            CurrentPage = pageNumber,
            PageSize = pageSize,
            TotalCount = count,
            TotalPages = count == 0 ? 0 : (count - 1) / pageSize + 1
        };
    }

    public MetaData MetaData { get; set; }

    public static PagedList<T> ToPagedList(IEnumerable<T> source, int pageNumber, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(source);
        int offset = GetOffset(pageNumber, pageSize);
        if (source.TryGetNonEnumeratedCount(out int count))
        {
            return new PagedList<T>(source.Skip(offset).Take(pageSize).ToList(), count, pageNumber, pageSize);
        }

        List<T> items = [];
        long totalCount = 0;
        foreach (T item in source)
        {
            if (totalCount >= offset && items.Count < pageSize)
            {
                items.Add(item);
            }

            totalCount++;
        }

        return new PagedList<T>(items, totalCount, pageNumber, pageSize);
    }

    public static int GetOffset(int pageNumber, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, AppConstants.Pagination.FirstPage);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, AppConstants.Pagination.MinPageSize);
        long offset = ((long)pageNumber - AppConstants.Pagination.FirstPage) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, int.MaxValue, nameof(pageNumber));
        return (int)offset;
    }
}