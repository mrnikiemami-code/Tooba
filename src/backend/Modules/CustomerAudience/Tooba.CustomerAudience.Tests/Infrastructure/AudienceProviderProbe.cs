using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

internal sealed class AudienceProviderProbe : DbCommandInterceptor
{
    private int count;
    internal int Count => Volatile.Read(ref count);
    internal Action? AfterStateWrite { get; set; }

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

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        int result, CancellationToken cancellationToken = default)
    {
        if (result > 0 && command.CommandText.TrimStart().StartsWith(
            "INSERT INTO customer_audience.audience_customer_states(", StringComparison.Ordinal))
            AfterStateWrite?.Invoke();
        return new(result);
    }
}
