using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

internal sealed class AudienceProviderProbe : DbCommandInterceptor
{
    private int count;
    private int cleanupPasses;
    internal int CleanupPasses => Volatile.Read(ref cleanupPasses);
    internal int Count => Volatile.Read(ref count);
    internal string? LastFailure { get; private set; }
    internal void ResetFailure() => LastFailure = null;
    internal Action? AfterStateWrite { get; set; }
    internal Action<int>? AfterCleanupBatch { get; set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref count);
        return new(result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref count);
        return new(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref count);
        return new(result);
    }

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        // SQL template's first line only; never record parameter values, connection or credentials.
        LastFailure = command.CommandText.TrimStart().Split('\n')[0].Trim()
            + $" | {eventData.Duration.TotalMilliseconds:F0} ms | {eventData.Exception.GetType().Name}";
        if (eventData.Exception is PostgresException postgres)
        {
            // Structured server origin, not SQL parameters, Detail or raw server logs.
            var hint = postgres.Hint ?? string.Empty;
            var setting = new[] { "max_pred_locks_per_transaction", "max_locks_per_transaction", "shared_buffers" }
                .FirstOrDefault(name => hint.Contains(name, StringComparison.OrdinalIgnoreCase)) ?? "not-reported";
            LastFailure += $" | SQLSTATE={postgres.SqlState}; routine={postgres.Routine}; file={postgres.File}; line={postgres.Line}; hintSetting={setting}";
        }
        return Task.CompletedTask;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        int result, CancellationToken cancellationToken = default)
    {
        if (result > 0 && command.CommandText.TrimStart().StartsWith(
            "INSERT INTO customer_audience.audience_customer_states(", StringComparison.Ordinal))
            AfterStateWrite?.Invoke();
        if (command.CommandText.TrimStart().StartsWith("WITH batch AS", StringComparison.Ordinal)
            && command.CommandText.Contains("DELETE FROM customer_audience.audience_bulk_rows", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref cleanupPasses);
            AfterCleanupBatch?.Invoke(result);
        }
        return new(result);
    }
}
