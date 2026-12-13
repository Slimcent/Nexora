using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexora.Data.Context;

namespace Nexora.Data.Extensions;

public static class DatabaseApplicationLockExtensions
{
    public static async Task AcquireApplicationLockAsync(this NexoraDbContext context, string resource, CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction = context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("An active database transaction is required for the application lock.");

        await using DbCommand command = context.Database.GetDbConnection().CreateCommand();

        command.Transaction = transaction.GetDbTransaction();
        command.CommandTimeout = context.Database.GetCommandTimeout() ?? command.CommandTimeout;

        command.CommandText = """
            DECLARE @result int;

            EXEC @result = sys.sp_getapplock
                @Resource = @resource,
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction';

            SELECT @result;
            """;

        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "@resource";
        parameter.Value = resource;
        command.Parameters.Add(parameter);

        object? result = await command.ExecuteScalarAsync(cancellationToken);

        if (result is not int lockResult || lockResult < 0)
        {
            throw new InvalidOperationException($"Could not acquire the database application lock '{resource}'. Result: {result ?? "NULL"}.");
        }
    }
}