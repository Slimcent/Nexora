using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Data.Context;
using Nexora.Data.Interfaces;

namespace Nexora.IntegrationTests.Data.Context;

internal sealed class SqliteTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public SqliteTestDatabase()
    {
        try
        {
            _connection.Open();
            _connection.CreateCollation("Latin1_General_100_BIN2", string.CompareOrdinal);
            _connection.CreateFunction<string, int>("LEN", value => value.Length);

            using NexoraDbContext context = CreateContext();
            using SqliteCommand schema = _connection.CreateCommand();
            // SQLite uses TEXT for the SQL Server model's unbounded strings.
            schema.CommandText = context.Database.GenerateCreateScript().Replace("nvarchar(max)", "TEXT", StringComparison.OrdinalIgnoreCase);
            schema.ExecuteNonQuery();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public NexoraDbContext CreateContext(ICurrentUser? currentUser = null, TimeProvider? clock = null, params IInterceptor[] interceptors)
    {
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options;
        return new NexoraDbContext(options, currentUser, clock);
    }

    public void Dispose() => _connection.Dispose();
}
