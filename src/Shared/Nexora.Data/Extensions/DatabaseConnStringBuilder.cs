using Microsoft.Data.SqlClient;
using Nexora.Models.Configurations;

namespace Nexora.Data.Extensions;

public static class DatabaseConnStringBuilder
{
    public static string BuildConnectionString(this DatabaseConfig? configuration, string? connectionString)
    {
        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString ?? string.Empty);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("ConnectionStrings:Nexora is not a valid SQL Server connection string.");
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("ConnectionStrings:Nexora contains an invalid SQL Server setting.");
        }

        if (!string.IsNullOrWhiteSpace(configuration?.Host))
        {
            builder.DataSource = configuration.Host.Trim();
        }

        if (!string.IsNullOrWhiteSpace(configuration?.Name))
        {
            builder.InitialCatalog = configuration.Name.Trim();
        }

        bool hasUsername = !string.IsNullOrWhiteSpace(configuration?.Username);
        bool hasPassword = !string.IsNullOrWhiteSpace(configuration?.Password);
        List<string> errors = new();

        if (hasUsername && hasPassword)
        {
            builder.IntegratedSecurity = false;
            builder.Authentication = SqlAuthenticationMethod.SqlPassword;
            builder.UserID = configuration!.Username!.Trim();
            builder.Password = configuration.Password;
        }
        else if (hasUsername || hasPassword)
        {
            errors.Add("Database:Username and Database:Password must be supplied together to override authentication.");
        }

        if (string.IsNullOrWhiteSpace(builder.DataSource))
        {
            errors.Add("Set the SQL Server host in ConnectionStrings:Nexora or Database:Host.");
        }

        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
        {
            errors.Add("Set the SQL Server database name in ConnectionStrings:Nexora or Database:Name.");
        }

        if (builder.IntegratedSecurity)
        {
            if (builder.Authentication != SqlAuthenticationMethod.NotSpecified)
            {
                errors.Add("Integrated Security cannot be combined with a separate SQL Server authentication mode.");
            }
        }
        else if (builder.Authentication is SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword
            && (string.IsNullOrWhiteSpace(builder.UserID) || string.IsNullOrWhiteSpace(builder.Password)))
        {
            errors.Add("SQL Server password authentication requires a username and password. Windows authentication requires Integrated Security.");
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        return builder.ConnectionString;
    }
}