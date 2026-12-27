using Nexora.Models.Configurations;
using Nexora.Models.Constants;

namespace Nexora.Models.Extensions;

public static class SeedValidationExtensions
{
    public static Seed Validate(this Seed seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        List<string> errors = new();
        Seed required = Seed.Foundation;

        ValidateLookups(nameof(seed.UserTypes), seed.UserTypes, required.UserTypes, errors);
        ValidateLookups(nameof(seed.RoleTypes), seed.RoleTypes, required.RoleTypes, errors);
        ValidateLookups(nameof(seed.AuditOutcomes), seed.AuditOutcomes.Select(entry => (entry.Code, entry.Name)), required.AuditOutcomes.Select(entry => (entry.Code, entry.Name)), errors);
        ValidateLookups(nameof(seed.QrCodeTypes), seed.QrCodeTypes, required.QrCodeTypes, errors);
        ValidateLookups(nameof(seed.InvitationStatuses), seed.InvitationStatuses, required.InvitationStatuses, errors);
        ValidateLookups(nameof(seed.SubscriptionStatuses), seed.SubscriptionStatuses, required.SubscriptionStatuses, errors);
        ValidateLookups(nameof(seed.InvoiceStatuses), seed.InvoiceStatuses, required.InvoiceStatuses, errors);
        ValidateLookups(nameof(seed.PaymentStatuses), seed.PaymentStatuses, required.PaymentStatuses, errors);
        if (seed.AuditOutcomes.Any(outcome => string.IsNullOrWhiteSpace(outcome.Description) || outcome.Description.Length > 500))
        {
            errors.Add("Audit outcome descriptions must contain 1–500 characters.");
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> roleCodes = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> genderCodes = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string code, string name) in seed.Genders)
        {
            if (!IsValidCode(code) || !genderCodes.Add(code))
            {
                errors.Add($"Gender codes must be nonempty, unique and no longer than {SeedingConstants.MaxCodeLength} characters.");
            }

            if (string.IsNullOrWhiteSpace(name) || name.Length > 50)
            {
                errors.Add("Gender names must contain 1–50 characters.");
            }
        }

        foreach ((string code, string name) in required.Genders)
        {
            if (!seed.Genders.Any(gender => Matches(gender.Code, code) && Matches(gender.Name, name)))
            {
                errors.Add($"Genders must include {name} with code {code}.");
            }
        }

        HashSet<string> roleTypes = seed.RoleTypes.Select(type => type.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach ((string code, string name, string description, string roleTypeCode) in seed.Roles)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || !names.Add(name))
            {
                errors.Add("Role names must be nonempty, unique and no longer than 256 characters.");
            }

            if (!IsValidCode(code) || !roleCodes.Add(code))
            {
                errors.Add($"Role codes must be nonempty, globally unique and no longer than {SeedingConstants.MaxCodeLength} characters.");
            }

            if (string.IsNullOrWhiteSpace(description) || description.Length > 500)
            {
                errors.Add("Role descriptions must contain 1–500 characters.");
            }

            if (!roleTypes.Contains(roleTypeCode))
            {
                errors.Add("Each role must reference a defined role type.");
            }
        }

        foreach ((string code, string name, string _, string roleTypeCode) in required.Roles)
        {
            if (!seed.Roles.Any(role => Matches(role.Code, code) && Matches(role.Name, name) && Matches(role.RoleTypeCode, roleTypeCode)))
            {
                errors.Add($"Roles must include {name} with its canonical code and role type.");
            }
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid foundation seed definitions. " + string.Join(" ", errors.Distinct()));
        }

        return seed;
    }

    private static void ValidateLookups(string group, IEnumerable<(string Code, string Name)> entries,
        IEnumerable<(string Code, string Name)> required, List<string> errors)
    {
        Dictionary<string, string> byCode = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string code, string name) in entries)
        {
            if (!IsValidCode(code) || !byCode.TryAdd(code, name))
            {
                errors.Add($"{group} codes must be nonempty, unique and no longer than {SeedingConstants.MaxCodeLength} characters.");
            }

            if (string.IsNullOrWhiteSpace(name) || name.Length > 50 || !names.Add(name))
            {
                errors.Add($"{group} names must be nonempty, unique and no longer than 50 characters.");
            }
        }

        foreach ((string code, string name) in required)
        {
            if (!byCode.TryGetValue(code, out string? configured) || !Matches(name, configured))
            {
                errors.Add($"{group} must include {name} with code {code}.");
            }
        }
    }

    private static bool IsValidCode(string code) =>
        !string.IsNullOrWhiteSpace(code) && code.Length <= SeedingConstants.MaxCodeLength && string.Equals(code, code.Trim(), StringComparison.Ordinal);

    private static bool Matches(string first, string second) =>
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}