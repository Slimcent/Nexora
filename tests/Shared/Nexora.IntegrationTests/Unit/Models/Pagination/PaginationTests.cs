using Nexora.Models.Pagination;
using Xunit;

namespace Nexora.IntegrationTests.Unit.Models.Pagination;

[Trait("Category", "Unit")]
public class PaginationTests
{
    [Fact]
    public void RequestDefaultsToFirstPageAndTenItems()
    {
        TestParameters parameters = new();

        Assert.Equal(1, parameters.PageNumber);
        Assert.Equal(10, parameters.PageSize);
        Assert.Null(parameters.OrderBy);
        Assert.Null(parameters.SearchTerm);
    }

    [Theory]
    [InlineData(-5, 0, 1, 1)]
    [InlineData(0, -5, 1, 1)]
    [InlineData(3, 101, 3, 100)]
    public void RequestNormalisesPageNumberAndCapsPageSize(int page, int size, int expectedPage, int expectedSize)
    {
        TestParameters parameters = new() { PageNumber = page, PageSize = size };

        Assert.Equal(expectedPage, parameters.PageNumber);
        Assert.Equal(expectedSize, parameters.PageSize);
    }

    [Theory]
    [InlineData(1, 3, false, false)]
    [InlineData(1, 11, false, true)]
    [InlineData(2, 11, true, true)]
    [InlineData(3, 11, true, false)]
    [InlineData(1, 0, false, false)]
    public void MetadataDescribesPagePosition(int page, long totalCount, bool hasPrevious, bool hasNext)
    {
        MetaData metadata = new PagedList<int>([], totalCount, page, 5).MetaData;

        Assert.Equal(page, metadata.CurrentPage);
        Assert.Equal(5, metadata.PageSize);
        Assert.Equal(totalCount, metadata.TotalCount);
        Assert.Equal(totalCount == 11 ? 3 : totalCount == 3 ? 1 : 0, metadata.TotalPages);
        Assert.Equal(hasPrevious, metadata.HasPrevious);
        Assert.Equal(hasNext, metadata.HasNext);
    }

    [Fact]
    public void InMemoryPaginationRetainsOrderingAndEnumeratesStreamingSourcesOnce()
    {
        int[] source = [10, 20, 30, 40, 50];
        int enumerations = 0;

        IEnumerable<int> Stream()
        {
            enumerations++;
            foreach (int item in source)
            {
                yield return item;
            }
        }

        PagedList<int> materialised = PagedList<int>.ToPagedList(source, 2, 2);
        PagedList<int> streamed = PagedList<int>.ToPagedList(Stream(), 2, 2);
        Assert.Equal([30, 40], materialised);
        Assert.Equal(materialised.ToArray(), streamed.ToArray());
        Assert.Equal(5, streamed.MetaData.TotalCount);
        Assert.Equal(1, enumerations);
    }

    [Fact]
    public void MetadataAndOffsetHandleIntegerBoundaries()
    {
        Assert.Equal(long.MaxValue, new PagedList<int>([], long.MaxValue, 1, 1).MetaData.TotalPages);
        Assert.Equal(long.MaxValue / 2 + 1, new PagedList<int>([], long.MaxValue, 1, 2).MetaData.TotalPages);
        Assert.Equal(int.MaxValue - 1, PagedList<int>.GetOffset(int.MaxValue, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedList<int>.ToPagedList([1], int.MaxValue, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedList<int>.ToPagedList([1], 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedList<int>.ToPagedList([1], 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PagedList<int>([], -1, 1, 1));
    }

    [Fact]
    public void ResponseContractRetainsSourceMetadataAndProjectedItems()
    {
        PagedList<int> page = new([7], 3, 2, 1);
        PagedResponse<string> response = new()
        {
            MetaData = page.MetaData,
            Items = page.Select(item => $"Item {item}").ToList()
        };

        Assert.Same(page.MetaData, response.MetaData);
        Assert.Equal(3, response.MetaData!.TotalCount);
        Assert.Equal("Item 7", Assert.Single(response.Items!));
    }

    private sealed class TestParameters : RequestParameters
    {
    }
}
