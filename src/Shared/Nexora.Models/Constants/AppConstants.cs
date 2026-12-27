namespace Nexora.Models.Constants;

public static class AppConstants
{
    public const int MaxCodeLength = 64;

    public static class Auditing
    {
        public const string RowVersionProperty = "RowVersion";
        public const string SuccessOutcome = "Success";
        public const string CreatedEvent = "Created";
        public const string UpdatedEvent = "Updated";
        public const string DeletedEvent = "Deleted";

        public static IReadOnlyList<string> SensitiveKeywords { get; } = Array.AsReadOnly<string>(["Password", "Token", "Secret", "Credential"]);
    }

    public static class Http
    {
        public const string CorrelationIdHeader = "X-Correlation-ID";
        public const string CorrelationIdActivityTag = "app.correlation_id";
        public const int MaxCorrelationIdLength = 64;

        public static class DeviceLocationHeaders
        {
            public const string Latitude = "X-Device-Latitude";
            public const string Longitude = "X-Device-Longitude";
            public const string Accuracy = "X-Device-Accuracy";
            public const string CapturedAt = "X-Device-Location-Captured-At";
        }
    }

    public static class Identity
    {
        public const string LegacyUserIdClaim = "Id";
    }

    public static class Location
    {
        public const int MaxLatitude = 90;
        public const int MaxLongitude = 180;
        public const int MaxCountryLength = 100;
        public const int MaxLocalityLength = 150;
    }

    public static class Pagination
    {
        public const int FirstPage = 1;
        public const int MinPageSize = 1;
        public const int DefaultPageSize = 10;
        public const int MaxPageSize = 100;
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

    public static class UserTypes
    {
        public const string StaffCode = "STAFF";
        public const string CustomerCode = "CUSTOMER";
    }

    public static class RoleTypes
    {
        public const string PlatformCode = "PLATFORM";
        public const string OrganisationCode = "ORGANISATION";
    }

    public static class Roles
    {
        public const string SuperAdminCode = "SUPER_ADMIN";
        public const string SuperAdminName = "super-admin";
        public const string SupportCode = "SUPPORT";
        public const string SupportName = "support";
        public const string OwnerCode = "OWNER";
        public const string OwnerName = "owner";
        public const string AdminCode = "ADMIN";
        public const string AdminName = "admin";
        public const string MemberCode = "MEMBER";
        public const string MemberName = "member";

        public static IReadOnlyList<(string Code, string Name)> Reserved { get; } = Array.AsReadOnly(
            new[] { (SuperAdminCode, SuperAdminName), (SupportCode, SupportName), (OwnerCode, OwnerName), (AdminCode, AdminName), (MemberCode, MemberName) });
    }

    public static class AuditOutcomes
    {
        public const string SuccessCode = "SUCCESS";
        public const string FailedCode = "FAILED";
        public const string DeniedCode = "DENIED";
    }

    public static class QrCodeTypes
    {
        public const string StaticCode = "STATIC";
        public const string DynamicCode = "DYNAMIC";
    }

    public static class Plans
    {
        public const string FreeCode = "FREE";
    }

    public static class SubscriptionStatuses
    {
        public const string TrialCode = "TRIAL";
        public const string ActiveCode = "ACTIVE";
        public const string PastDueCode = "PAST_DUE";
        public const string CancelledCode = "CANCELLED";
        public const string ExpiredCode = "EXPIRED";
    }

    public static class InvoiceStatuses
    {
        public const string OpenCode = "OPEN";
        public const string PaidCode = "PAID";
        public const string VoidCode = "VOID";
    }

    public static class PaymentStatuses
    {
        public const string PendingCode = "PENDING";
        public const string SucceededCode = "SUCCEEDED";
        public const string FailedCode = "FAILED";
    }

    public static class Genders
    {
        public const string MaleCode = "MALE";
        public const string FemaleCode = "FEMALE";
    }

    public static class InvitationEndpoints
    {
        public const string CreateInvitation = "create-invitation";
        public const string CreateInvitations = "create-invitations";
        public const string GetInvitation = "get-invitation";
        public const string GetInvitations = "get-invitations";
        public const string GetMyInvitations = "get-my-invitations";
        public const string GetUserInvitations = "get-user-invitations";
        public const string ValidateInvitation = "validate-invitation";
        public const string AcceptInvitation = "accept-invitation";
        public const string DeclineInvitation = "decline-invitation";
        public const string RevokeInvitation = "revoke-invitation";
        public const string ResendInvitation = "resend-invitation";
        public const string GetInvitationStatistics = "get-invitation-statistics";
        public const string GetOrganisationInvitations = "get-organisation-invitations";
    }

    public static class InvitationStatuses
    {
        public const string PendingCode = "PENDING";
        public const string AcceptedCode = "ACCEPTED";
        public const string DeclinedCode = "DECLINED";
        public const string RevokedCode = "REVOKED";
        public const string ExpiredCode = "EXPIRED";
    }
}