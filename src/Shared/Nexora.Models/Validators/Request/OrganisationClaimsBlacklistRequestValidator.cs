
using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request
{
    public class OrganisationClaimsBlacklistRequestValidator : AbstractValidator<OrganisationClaimsBlacklistRequest>
    {
        public OrganisationClaimsBlacklistRequestValidator()
        {
            RuleFor(x => x.OrganisationId)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("Provide an organisation ID.")
                .Must(x => Guid.TryParseExact(x, "D", out _))
                .WithMessage("Provide an organisation ID in hyphenated GUID format.");

            RuleFor(x => x.RoleId)
                .Must(x => Guid.TryParseExact(x, "D", out _))
                .WithMessage("Provide a role ID in hyphenated GUID format.")
                .When(x => x.RoleId is not null);

            RuleFor(x => x.Claims)
                .NotNull()
                .WithMessage("Provide a claim list.");

            RuleForEach(x => x.Claims)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("Provide a claim value.")
                .Must(x => x.Trim().Length <= 128 && !x.Any(char.IsControl))
                .WithMessage("Provide a claim value of at most 128 characters with no control characters.");
        }
    }
}
