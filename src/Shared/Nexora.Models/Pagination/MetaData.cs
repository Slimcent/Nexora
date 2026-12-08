using Nexora.Models.Constants;

namespace Nexora.Models.Pagination;

public class MetaData
{
    public int CurrentPage { get; set; }
    public long TotalPages { get; set; }
    public int PageSize { get; set; }
    public long TotalCount { get; set; }

    public bool HasPrevious => CurrentPage > AppConstants.Pagination.FirstPage;
    public bool HasNext => CurrentPage < TotalPages;
}