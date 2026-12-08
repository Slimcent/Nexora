namespace Nexora.Models.Constants;

public static class SeedingConstants
{
    public const int MaxCodeLength = 64;

    public static class Operations
    {
        public const string LockResource = "Nexora.ReferenceData";
        public static readonly (string Code, int Version) AuditOutcomeV1 = ("AUDIT_OUTCOME", 1);
        public static readonly (string Code, int Version) UserTypeV1 = ("USER_TYPE", 1);
        public static readonly (string Code, int Version) RoleTypeV1 = ("ROLE_TYPE", 1);
        public static readonly (string Code, int Version) QrCodeTypeV1 = ("QR_CODE_TYPE", 1);
        public static readonly (string Code, int Version) SubscriptionStatusV1 = ("SUBSCRIPTION_STATUS", 1);
        public static readonly (string Code, int Version) InvoiceStatusV1 = ("INVOICE_STATUS", 1);
        public static readonly (string Code, int Version) PaymentStatusV1 = ("PAYMENT_STATUS", 1);
        public static readonly (string Code, int Version) GenderV1 = ("GENDER", 1);
        public static readonly (string Code, int Version) RoleV1 = ("ROLE", 1);
        public static readonly (string Code, int Version) CustomerRoleV1 = ("CUSTOMER_ROLE", 1);
        public static readonly (string Code, int Version) RoleClaimsV1 = ("ROLE_CLAIMS", 1);
        public static readonly (string Code, int Version) MenuV1 = ("MENU", 1);
    }

    public static class UserTypes
    {
        public const string StaffCode = "STAFF";
        public const string StaffName = "Staff";

        public const string CustomerCode = "CUSTOMER";
        public const string CustomerName = "Customer";
    }

    public static class RoleTypes
    {
        public const string PlatformCode = "PLATFORM";
        public const string PlatformName = "Platform";

        public const string OrganisationCode = "ORGANISATION";
        public const string OrganisationName = "Organisation";
    }

    public static class AuditOutcomes
    {
        public const string SuccessCode = "SUCCESS";
        public const string SuccessDescription = "The operation completed successfully.";

        public const string FailedCode = "FAILED";
        public const string FailedName = "Failed";
        public const string FailedDescription = "The operation failed.";

        public const string DeniedCode = "DENIED";
        public const string DeniedName = "Denied";
        public const string DeniedDescription = "The operation was rejected or not permitted.";
    }

    public static class QrCodeTypes
    {
        public const string StaticCode = "STATIC";
        public const string StaticName = "Static";

        public const string DynamicCode = "DYNAMIC";
        public const string DynamicName = "Dynamic";
    }

    public static class SubscriptionStatuses
    {
        public const string TrialCode = "TRIAL";
        public const string TrialName = "Trial";

        public const string ActiveCode = "ACTIVE";
        public const string ActiveName = "Active";

        public const string PastDueCode = "PAST_DUE";
        public const string PastDueName = "PastDue";

        public const string CancelledCode = "CANCELLED";
        public const string CancelledName = "Cancelled";

        public const string ExpiredCode = "EXPIRED";
        public const string ExpiredName = "Expired";
    }

    public static class InvoiceStatuses
    {
        public const string OpenCode = "OPEN";
        public const string OpenName = "Open";

        public const string PaidCode = "PAID";
        public const string PaidName = "Paid";

        public const string VoidCode = "VOID";
        public const string VoidName = "Void";
    }

    public static class PaymentStatuses
    {
        public const string PendingCode = "PENDING";
        public const string PendingName = "Pending";

        public const string SucceededCode = "SUCCEEDED";
        public const string SucceededName = "Succeeded";

        public const string FailedCode = "FAILED";
        public const string FailedName = "Failed";
    }

    public static class Genders
    {
        public const string MaleCode = "MALE";
        public const string MaleName = "Male";
        public const string FemaleCode = "FEMALE";
        public const string FemaleName = "Female";
    }

    public static class Administration
    {
        public const string ClaimType = "permission";
        public const string MenuName = "Administration";

        public static IReadOnlyList<string> PermissionCodes { get; } = Array.AsReadOnly<string>(
        [
            "create-menu", "get-all-menus", "get-menu-claims", "add-claims-to-menu",
            "all-roles", "get-role-claims", "get-all-claims", "update-role-claims", "get-all-permissions"
        ]);
    }

    public static class Roles
    {
        public const string CustomerCode = "CUSTOMER";
        public const string CustomerName = "Customer";
        public const string CustomerDescription = "Platform customer";

        public const string SuperAdminCode = "SUPER_ADMIN";
        public const string SuperAdminName = "SuperAdmin";
        public const string SuperAdminDescription = "Platform administrator";

        public const string SupportCode = "SUPPORT";
        public const string SupportName = "Support";
        public const string SupportDescription = "Platform support";

        public const string OwnerCode = "OWNER";
        public const string OwnerName = "Owner";
        public const string OwnerDescription = "Organisation owner";

        public const string AdminCode = "ADMIN";
        public const string AdminName = "Admin";
        public const string AdminDescription = "Organisation administrator";

        public const string MemberCode = "MEMBER";
        public const string MemberName = "Member";
        public const string MemberDescription = "Organisation member";
    }
}