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
        PostgresException postgres => IsRawWriteConflict(postgres),
        // Npgsql's non-retrying EF execution strategy wraps a transient provider failure.
        // Match the structured cause, not every InvalidOperationException or every transient error.
        InvalidOperationException { InnerException: DbUpdateException { InnerException: PostgresException postgres } }
            => IsWriteConflict(postgres),
        InvalidOperationException { InnerException: PostgresException postgres } => IsRawWriteConflict(postgres),
        _ => false
    };

    // Only raw unique violations owned by the exact audience mutation are typed conflicts.
    private static bool IsRawWriteConflict(PostgresException exception) =>
        IsTransactionConflict(exception) || (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
            exception.ConstraintName is "pk_audience_assignment_periods" or "pk_audience_customer_states"
                or "ux_audience_current_level" or "ux_audience_current_group");

    // Do not turn caller cancellation or arbitrary InvalidOperationException into availability errors.
    internal static bool IsReadTimeout(Exception exception) => exception switch
    {
        NpgsqlException { InnerException: TimeoutException } => true,
        DbUpdateException { InnerException: NpgsqlException { InnerException: TimeoutException } } => true,
        InvalidOperationException { InnerException: NpgsqlException { InnerException: TimeoutException } } => true,
        InvalidOperationException { InnerException: DbUpdateException { InnerException: NpgsqlException { InnerException: TimeoutException } } } => true,
        _ => false
    };

    private static bool IsTransactionConflict(PostgresException exception) =>
        exception.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;

    private static bool IsWriteConflict(PostgresException exception) =>
        IsTransactionConflict(exception) || exception.SqlState == PostgresErrorCodes.UniqueViolation;
}
