using FluentValidation;
using Nexora.Models.Dtos.Requests;

namespace Nexora.Models.Validators.Request;

public class AuditTrailRequestValidator : AbstractValidator<AuditTrailRequest>
{
    public AuditTrailRequestValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From.HasValue && x.To.HasValue);
    }
}