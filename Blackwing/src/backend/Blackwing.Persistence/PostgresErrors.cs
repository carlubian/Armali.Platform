using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blackwing.Persistence;

/// <summary>Recognises PostgreSQL constraint violations surfaced by EF Core.</summary>
public static class PostgresErrors
{
    /// <summary>
    /// True when the save failed on the named unique index or constraint, so the
    /// caller can map it to a stable conflict error (for example a duplicate tag name).
    /// </summary>
    public static bool IsUniqueViolation(DbUpdateException exception, string constraintName)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        } postgres
            && string.Equals(postgres.ConstraintName, constraintName, StringComparison.Ordinal);
    }

    /// <summary>True when the save failed on a foreign key (for example a cross-owner link).</summary>
    public static bool IsForeignKeyViolation(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
    }
}
