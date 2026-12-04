using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Data;

/// <summary>
/// Detects unique-constraint violations raised by SQLite so controllers can
/// translate them into a 409 Conflict instead of a generic 500.
/// </summary>
public static class DbUpdateExceptionExtensions
{
    private const int SqliteConstraintErrorCode = 19;

    public static bool IsUniqueConstraintViolation(this DbUpdateException exception)
    {
        return exception.InnerException is SqliteException sqliteException
            && sqliteException.SqliteErrorCode == SqliteConstraintErrorCode
            && sqliteException.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);
    }
}
