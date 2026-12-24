using Microsoft.Data.SqlClient;

namespace Nexora.Data.Extensions;

public static class SqlServerExceptionExtensions
{
    public static bool ContainsSqlServerError(this Exception exception, int number)
    {
        if (exception is SqlException sql && sql.Errors.Cast<SqlError>().Any(error => error.Number == number))
        {
            return true;
        }

        return exception is AggregateException aggregate
            ? aggregate.InnerExceptions.Any(inner => inner.ContainsSqlServerError(number))
            : exception.InnerException is Exception inner && inner.ContainsSqlServerError(number);
    }
}