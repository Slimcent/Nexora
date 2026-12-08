using Nexora.Models.Constants;

namespace Nexora.Models.Pagination;

public abstract class RequestParameters
{
    private int _pageNumber = AppConstants.Pagination.FirstPage;
    private int _pageSize = AppConstants.Pagination.DefaultPageSize;

    public int PageNumber
    {
        get => _pageNumber;
        set => _pageNumber = Math.Max(AppConstants.Pagination.FirstPage, value);
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = Math.Clamp(value, AppConstants.Pagination.MinPageSize, AppConstants.Pagination.MaxPageSize);
    }

    public string? OrderBy { get; set; }
    public string? SearchTerm { get; set; }
}