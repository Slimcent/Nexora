using FluentValidation;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Pagination;

namespace Nexora.Models.Validators.Request;

public class MenuIdRequestValidator : AbstractValidator<MenuIdRequest>
{
    public MenuIdRequestValidator()
    {
        RuleFor(x => x.MenuId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a menu ID in hyphenated GUID format.");
    }
}

public class AddClaimsToMenuRequestValidator : AbstractValidator<AddClaimsToMenuRequest>
{
    public AddClaimsToMenuRequestValidator()
    {
        RuleFor(x => x.MenuId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a menu ID in hyphenated GUID format.");
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
        RuleFor(x => x.Claims).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Provide at least one claim.")
            .Must(x => x.Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count).WithMessage("Claim values must be unique.");
        RuleForEach(x => x.Claims).NotEmpty().MaximumLength(128);
    }
}

public class MenuItemsRequestValidator : AbstractValidator<MenuItemsRequest>
{
    public MenuItemsRequestValidator()
    {
        RuleFor(x => x.Claims).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Provide at least one claim.")
            .Must(x => x.Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count).WithMessage("Claim values must be unique.");
        RuleForEach(x => x.Claims).NotEmpty().MaximumLength(128);
    }
}

public class GetMenuClaimsRequestValidator : AbstractValidator<GetMenuClaimsRequest>
{
    public GetMenuClaimsRequestValidator()
    {
        RuleFor(x => x.MenuId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a menu ID in hyphenated GUID format.");
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
    }
}

public class MenuAndClaimRequestValidator : AbstractValidator<MenuAndClaimRequest>
{
    public MenuAndClaimRequestValidator()
    {
        Include(new MenuPaginationValidator(nameof(Nexora.Models.Entities.Menus.MenuClaim.ClaimValue)));
        RuleFor(x => x.MenuId).Must(x => Guid.TryParseExact(x, "D", out _)).WithMessage("Provide a menu ID in hyphenated GUID format.");
    }
}

public class MenuRequestValidator : AbstractValidator<MenuRequest>
{
    public MenuRequestValidator()
    {
        Include(new MenuPaginationValidator(nameof(CreateUpdateMenuRequest.Name)));
        RuleFor(x => x.RoleTypeId).GreaterThan(0);
    }
}

internal class MenuPaginationValidator : AbstractValidator<RequestParameters>
{
    public MenuPaginationValidator(string sort)
    {
        RuleFor(x => x.PageNumber).Must((x, _) => x.RequestedPageNumber >= AppConstants.Pagination.FirstPage && ((long)x.PageNumber - AppConstants.Pagination.FirstPage) * x.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(x => x.PageSize).Must((x, _) => x.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(x => x.OrderBy).Must(x => string.IsNullOrWhiteSpace(x) || string.Equals(x.Trim(), sort, StringComparison.OrdinalIgnoreCase))
            .WithMessage($"Sorting supports {sort}.");
        RuleFor(x => x.SearchTerm).Must(x => x is null || (x.Length <= 256 && !x.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
    }
}