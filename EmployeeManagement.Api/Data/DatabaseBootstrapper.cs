using System.Data;
using System.Data.Common;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;

namespace EmployeeManagement.Api.Data;

/// <summary>
/// Applies the EF Core migrations to the SQLite database.
/// <para>
/// Databases created by the former <c>EnsureCreated</c> bootstrap have no
/// migration history: they already contain the schema of the first migration.
/// Such a database is "baselined" (its first migration is recorded as applied)
/// and the pending migrations are then applied, so an existing installation
/// keeps its data and converges to the schema described by the migrations.
/// </para>
/// </summary>
public static class DatabaseBootstrapper
{
    private const string MigrationHistoryTable = "__EFMigrationsHistory";

    public static async Task MigrateAsync(AppDbContext context, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);

        var baselineId = await BaselineLegacyDatabaseAsync(context, logger);

        if (baselineId is not null)
        {
            logger.LogInformation(
                "The legacy database was baselined on migration {MigrationId}; the pending migrations are applied now.",
                baselineId);
        }

        await context.Database.MigrateAsync();

        // The write-ahead log is enabled once the schema exists: SQLite refuses
        // to change the journal mode of a database that has not been written.
        await EnableWriteAheadLogAsync(context, logger);
    }

    private static async Task EnableWriteAheadLogAsync(AppDbContext context, ILogger logger)
    {
        var connection = context.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        try
        {
            SqlitePragmaInterceptor.EnableWriteAheadLog(connection);
            logger.LogInformation("The SQLite database uses the write-ahead log (WAL).");
        }
        catch (Exception exception)
        {
            // The application remains usable without the write-ahead log: the
            // failure is logged instead of preventing the start-up.
            logger.LogWarning(exception, "The SQLite write-ahead log could not be enabled.");
        }
        finally
        {
            if (shouldClose)
            {
                connection.Close();
            }
        }
    }

    /// <summary>
    /// Records the first migration as applied when the database already contains
    /// the legacy schema but no migration history. Returns the migration id that
    /// was baselined, or null when nothing had to be done.
    /// </summary>
    private static async Task<string?> BaselineLegacyDatabaseAsync(AppDbContext context, ILogger logger)
    {
        var migrations = context.Database.GetMigrations().ToArray();
        if (migrations.Length == 0)
        {
            return null;
        }

        var connection = context.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            connection.Open();
        }

        try
        {
            // A brand new database is created by the migrations themselves.
            if (!await HasApplicationTablesAsync(connection))
            {
                return null;
            }

            // A database that already tracks its migrations is left untouched.
            if (await HasMigrationHistoryAsync(connection))
            {
                return null;
            }

            var baselineIds = await ResolveBaselineMigrationsAsync(connection, migrations);

            foreach (var baselineId in baselineIds)
            {
                await RecordMigrationAsync(connection, baselineId, GetProductVersion());
            }

            logger.LogWarning(
                "The database predates the EF Core migrations and was baselined on {MigrationIds}. "
                + "Back it up before the first deployment of the migration pipeline.",
                string.Join(", ", baselineIds));

            return baselineIds[0];
        }
        finally
        {
            if (shouldClose)
            {
                connection.Close();
            }
        }
    }

    /// <summary>
    /// Determines the migrations that are already applied in a legacy database.
    /// <list type="bullet">
    /// <item><description>A database created by the former <c>EnsureCreated</c> bootstrap
    /// contains the schema of the first migration: it is baselined on it so the
    /// pending migrations create the authentication tables.</description></item>
    /// <item><description>A database created by a recent <c>EnsureCreated</c> run already
    /// contains the authentication tables: every migration is baselined.</description></item>
    /// </list>
    /// </summary>
    private static async Task<IReadOnlyList<string>> ResolveBaselineMigrationsAsync(
        DbConnection connection,
        IReadOnlyList<string> migrations)
    {
        if (await TableExistsAsync(connection, "UserTokens"))
        {
            return migrations;
        }

        return new[] { migrations[0] };
    }

    private static async Task<bool> HasApplicationTablesAsync(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";

        var result = await command.ExecuteScalarAsync();
        return result is long count && count > 0;
    }

    /// <summary>
    /// Tells whether the database already records applied migrations. An empty
    /// history table is treated as "not tracked": the database is then
    /// baselined like a legacy one.
    /// </summary>
    private static async Task<bool> HasMigrationHistoryAsync(DbConnection connection)
    {
        if (!await TableExistsAsync(connection, MigrationHistoryTable))
        {
            return false;
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM \"{MigrationHistoryTable}\";";

        var result = await command.ExecuteScalarAsync();
        return result is long count && count > 0;
    }

    private static async Task<bool> TableExistsAsync(DbConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "$name";
        parameter.Value = table;
        command.Parameters.Add(parameter);

        var result = await command.ExecuteScalarAsync();
        return result is long count && count > 0;
    }

    private static async Task RecordMigrationAsync(DbConnection connection, string migrationId, string productVersion)
    {
        using var create = connection.CreateCommand();
        create.CommandText =
            "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" ("
            + "\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, "
            + "\"ProductVersion\" TEXT NOT NULL);";
        await create.ExecuteNonQueryAsync();

        using var insert = connection.CreateCommand();
        insert.CommandText =
            "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ($id, $version);";
        var idParameter = insert.CreateParameter();
        idParameter.ParameterName = "$id";
        idParameter.Value = migrationId;
        insert.Parameters.Add(idParameter);
        var versionParameter = insert.CreateParameter();
        versionParameter.ParameterName = "$version";
        versionParameter.Value = productVersion;
        insert.Parameters.Add(versionParameter);

        await insert.ExecuteNonQueryAsync();
    }

    private static string GetProductVersion()
    {
        // The product version is informational: it records which EF Core version
        // owns the schema history.
        var version = typeof(DbContext).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        return string.IsNullOrWhiteSpace(version) ? "7.0.0" : version;
    }
}
