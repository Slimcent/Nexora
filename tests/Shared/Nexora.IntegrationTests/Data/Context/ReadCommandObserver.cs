using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Nexora.IntegrationTests.Data.Context;

internal sealed class ReadCommandObserver : DbCommandInterceptor
{
    public int Reads { get; private set; }
    public CancellationToken Token { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Reads++;
        Token = cancellationToken;
        return ValueTask.FromResult(result);
    }
}
