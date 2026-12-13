using FluentValidation;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Validators.Shared;

namespace Nexora.Models.Validators.Request;

public sealed class RoleRequestValidator : AbstractValidator<RoleRequest>
{
    public RoleRequestValidator()
    {
        RuleFor(request => request.PageNumber)
            .Must((request, _) => request.RequestedPageNumber >= AppConstants.Pagination.FirstPage
                && ((long)request.PageNumber - AppConstants.Pagination.FirstPage) * request.PageSize <= int.MaxValue)
            .WithMessage("The requested page is out of range.");
        RuleFor(request => request.PageSize)
            .Must((request, _) => request.RequestedPageSize is >= AppConstants.Pagination.MinPageSize and <= AppConstants.Pagination.MaxPageSize)
            .WithMessage("The requested page size is out of range.");
        RuleFor(request => request.OrderBy)
            .Must(order => string.IsNullOrWhiteSpace(order) || order.Trim().Equals(nameof(ApplicationRole.Name), StringComparison.OrdinalIgnoreCase)
                || order.Trim().Equals(nameof(ApplicationRole.Code), StringComparison.OrdinalIgnoreCase))
            .WithMessage("Role sorting supports name and code.");
        RuleFor(request => request.SearchTerm)
            .Must(term => term is null || (term.Trim().Length <= 256 && !term.Any(char.IsControl)))
            .WithMessage("Use a search term of at most 256 characters with no control characters.");
        RuleFor(request => request.RoleTypeId).GreaterThan(0);
    }
}