using Nexora.Models.Constants;

namespace Nexora.Models.Configurations;

public sealed class Seed
{
    public static Seed Foundation { get; } = new();

    public SeedAccount? AdminUser { get; init; }
    public SeedAccount? CustomerUser { get; init; }

    public IReadOnlyList<(string Code, string Name)> UserTypes { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.UserTypes.StaffCode, SeedingConstants.UserTypes.StaffName),
        (SeedingConstants.UserTypes.CustomerCode, SeedingConstants.UserTypes.CustomerName)
    ]);

    public IReadOnlyList<(string Code, string Name)> RoleTypes { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.RoleTypes.PlatformCode, SeedingConstants.RoleTypes.PlatformName),
        (SeedingConstants.RoleTypes.OrganisationCode, SeedingConstants.RoleTypes.OrganisationName)
    ]);

    public IReadOnlyList<(string Code, string Name, string Description)> AuditOutcomes { get; init; } = Array.AsReadOnly<(string Code, string Name, string Description)>(
    [
        (SeedingConstants.AuditOutcomes.SuccessCode, AppConstants.Auditing.SuccessOutcome, SeedingConstants.AuditOutcomes.SuccessDescription),
        (SeedingConstants.AuditOutcomes.FailedCode, SeedingConstants.AuditOutcomes.FailedName, SeedingConstants.AuditOutcomes.FailedDescription),
        (SeedingConstants.AuditOutcomes.DeniedCode, SeedingConstants.AuditOutcomes.DeniedName, SeedingConstants.AuditOutcomes.DeniedDescription)
    ]);

    public IReadOnlyList<(string Code, string Name)> QrCodeTypes { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.QrCodeTypes.StaticCode, SeedingConstants.QrCodeTypes.StaticName),
        (SeedingConstants.QrCodeTypes.DynamicCode, SeedingConstants.QrCodeTypes.DynamicName)
    ]);

    public IReadOnlyList<(string Code, string Name)> InvitationStatuses { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (AppConstants.InvitationStatuses.PendingCode, "Pending"),
        (AppConstants.InvitationStatuses.AcceptedCode, "Accepted"),
        (AppConstants.InvitationStatuses.DeclinedCode, "Declined"),
        (AppConstants.InvitationStatuses.RevokedCode, "Revoked"),
        (AppConstants.InvitationStatuses.ExpiredCode, "Expired")
    ]);

    public IReadOnlyList<(string Code, string Name)> SubscriptionStatuses { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.SubscriptionStatuses.TrialCode, SeedingConstants.SubscriptionStatuses.TrialName),
        (SeedingConstants.SubscriptionStatuses.ActiveCode, SeedingConstants.SubscriptionStatuses.ActiveName),
        (SeedingConstants.SubscriptionStatuses.PastDueCode, SeedingConstants.SubscriptionStatuses.PastDueName),
        (SeedingConstants.SubscriptionStatuses.CancelledCode, SeedingConstants.SubscriptionStatuses.CancelledName),
        (SeedingConstants.SubscriptionStatuses.ExpiredCode, SeedingConstants.SubscriptionStatuses.ExpiredName)
    ]);

    public IReadOnlyList<(string Code, string Name)> InvoiceStatuses { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.InvoiceStatuses.OpenCode, SeedingConstants.InvoiceStatuses.OpenName),
        (SeedingConstants.InvoiceStatuses.PaidCode, SeedingConstants.InvoiceStatuses.PaidName),
        (SeedingConstants.InvoiceStatuses.VoidCode, SeedingConstants.InvoiceStatuses.VoidName)
    ]);

    public IReadOnlyList<(string Code, string Name)> PaymentStatuses { get; init; } = Array.AsReadOnly<(string Code, string Name)>(
    [
        (SeedingConstants.PaymentStatuses.PendingCode, SeedingConstants.PaymentStatuses.PendingName),
        (SeedingConstants.PaymentStatuses.SucceededCode, SeedingConstants.PaymentStatuses.SucceededName),
        (SeedingConstants.PaymentStatuses.FailedCode, SeedingConstants.PaymentStatuses.FailedName)
    ]);

    public IReadOnlyList<(string Code, string Name)> Genders { get; init; } =
        Array.AsReadOnly<(string Code, string Name)>(
        [
            (SeedingConstants.Genders.MaleCode, SeedingConstants.Genders.MaleName),
            (SeedingConstants.Genders.FemaleCode, SeedingConstants.Genders.FemaleName)
        ]);

    public IReadOnlyList<(string Code, string Name, string Description, string RoleTypeCode)> Roles { get; init; } = Array.AsReadOnly<(string Code, string Name, string Description, string RoleTypeCode)>(
    [
        (SeedingConstants.Roles.SuperAdminCode, SeedingConstants.Roles.SuperAdminName, SeedingConstants.Roles.SuperAdminDescription, SeedingConstants.RoleTypes.PlatformCode),
        (SeedingConstants.Roles.SupportCode, SeedingConstants.Roles.SupportName, SeedingConstants.Roles.SupportDescription, SeedingConstants.RoleTypes.PlatformCode),
        (SeedingConstants.Roles.OwnerCode, SeedingConstants.Roles.OwnerName, SeedingConstants.Roles.OwnerDescription, SeedingConstants.RoleTypes.OrganisationCode),
        (SeedingConstants.Roles.AdminCode, SeedingConstants.Roles.AdminName, SeedingConstants.Roles.AdminDescription, SeedingConstants.RoleTypes.OrganisationCode),
        (SeedingConstants.Roles.MemberCode, SeedingConstants.Roles.MemberName, SeedingConstants.Roles.MemberDescription, SeedingConstants.RoleTypes.OrganisationCode)
    ]);
}