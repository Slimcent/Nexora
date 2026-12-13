using AutoMapper;
using Nexora.Models.Pagination;

namespace Nexora.Models.Mappings;

public sealed class PagedResponseProfile : Profile
{
    public PagedResponseProfile()
    {
        CreateMap(typeof(PagedList<>), typeof(PagedResponse<>))
            .ConvertUsing(typeof(PagedListToPagedResponseConverter<,>));
    }

    public sealed class PagedListToPagedResponseConverter<TSource, TDestination> : ITypeConverter<PagedList<TSource>, PagedResponse<TDestination>>
        where TDestination : class
    {
        public PagedResponse<TDestination> Convert(PagedList<TSource> source, PagedResponse<TDestination> destination, ResolutionContext context) => new()
        {
            MetaData = source.MetaData,
            Items = context.Mapper.Map<IEnumerable<TDestination>>(source)
        };
    }
}