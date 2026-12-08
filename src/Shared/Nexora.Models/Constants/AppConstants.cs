namespace Nexora.Models.Constants;

public static class AppConstants
{
    public static class Auditing
    {
        public const string RowVersionProperty = "RowVersion";
        public const string SuccessOutcome = "Success";
        public const string CreatedEvent = "Created";
        public const string UpdatedEvent = "Updated";
        public const string DeletedEvent = "Deleted";

        public static IReadOnlyList<string> SensitiveKeywords { get; } =
            Array.AsReadOnly<string>(["Password", "Token", "Secret", "Credential"]);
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
}