using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace EmployeeManagement.Api.Data;

/// <summary>
/// Applies the SQLite pragmas that make concurrent access safe and durable.
/// <list type="bullet">
/// <item><description><c>busy_timeout</c>: a writer waits instead of failing immediately
/// when another connection holds the lock. It is a per-connection setting, so it
/// is applied every time a connection is opened.</description></item>
/// <item><description><c>synchronous=NORMAL</c>: the recommended durability level in WAL
/// mode: a crash can lose the last transactions but never corrupts the database.
/// It is a per-connection setting as well.</description></item>
/// <item><description><c>journal_mode=WAL</c>: readers do not block the writer, which is
/// required as soon as the API serves concurrent requests. It is a persistent
/// property of the database file, so it is enabled once after the migrations
/// (see <see cref="EnableWriteAheadLog"/>).</description></item>
/// </list>
/// </summary>
public sealed class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    public const int DefaultBusyTimeoutSeconds = 30;

    private readonly ILogger<SqlitePragmaInterceptor>? _logger;

    public SqlitePragmaInterceptor(ILogger<SqlitePragmaInterceptor>? logger = null)
    {
        _logger = logger;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Apply(connection);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Apply(connection);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Switches the database file to the write-ahead log. The call is made once
    /// the schema exists: SQLite refuses to change the journal mode of a
    /// database that has not been written yet.
    /// </summary>
    public static void EnableWriteAheadLog(DbConnection connection)
    {
        if (connection is not SqliteConnection sqliteConnection || IsInMemory(sqliteConnection))
        {
            return;
        }

        ExecuteScalar(sqliteConnection, "PRAGMA journal_mode = WAL;");
    }

    private void Apply(DbConnection connection)
    {
        if (connection is not SqliteConnection sqliteConnection)
        {
            return;
        }

        // The in-memory provider has no journal file: the write-ahead log is
        // simply not available.
        if (IsInMemory(sqliteConnection))
        {
            return;
        }

        try
        {
            Execute(sqliteConnection, $"PRAGMA busy_timeout = {DefaultBusyTimeoutSeconds * 1000};");
            Execute(sqliteConnection, "PRAGMA synchronous = NORMAL;");
        }
        catch (SqliteException exception)
        {
            // The database stays usable in its previous journal mode: the
            // failure is logged instead of breaking the request.
            _logger?.LogWarning(exception, "The SQLite pragmas could not be applied to the connection.");
        }
    }

    private static bool IsInMemory(SqliteConnection connection)
    {
        var dataSource = connection.DataSource;
        return string.IsNullOrWhiteSpace(dataSource)
               || dataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase)
               || dataSource.StartsWith("file::memory:", StringComparison.OrdinalIgnoreCase);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static object? ExecuteScalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
