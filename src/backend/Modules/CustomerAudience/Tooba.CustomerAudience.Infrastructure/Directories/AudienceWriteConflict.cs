using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>تشخیص خطای همزمانی مالک بدون وابستگی به متن خطا یا تکرار خودکار تراکنش.</summary>
internal static class AudienceWriteConflict
{
    internal static bool IsConflict(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => true,
        DbUpdateException { InnerException: PostgresException postgres } => IsWriteConflict(postgres),
        PostgresException postgres => IsTransactionConflict(postgres),
        // Npgsql's non-retrying EF execution strategy wraps a transient provider failure.
        // Match the structured cause, not every InvalidOperationException or every transient error.
        InvalidOperationException { InnerException: DbUpdateException { InnerException: PostgresException postgres } }
            => IsTransactionConflict(postgres),
        InvalidOperationException { InnerException: PostgresException postgres } => IsTransactionConflict(postgres),
        _ => false
    };

    private static bool IsTransactionConflict(PostgresException exception) =>
        exception.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;

    private static bool IsWriteConflict(PostgresException exception) =>
        IsTransactionConflict(exception) || exception.SqlState == PostgresErrorCodes.UniqueViolation;
}
