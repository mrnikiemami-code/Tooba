using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceWriteConflictTests
{
    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    public void Transaction_conflicts_survive_provider_execution_strategy_wrapping(string state)
    {
        var postgres = new PostgresException("fixture", "ERROR", "ERROR", state);
        var update = new DbUpdateException("fixture", postgres);
        Assert.True(AudienceWriteConflict.IsConflict(postgres));
        Assert.True(AudienceWriteConflict.IsConflict(update));
        Assert.True(AudienceWriteConflict.IsConflict(new InvalidOperationException("fixture", update)));
        Assert.True(AudienceWriteConflict.IsConflict(new InvalidOperationException("fixture", postgres)));
    }

    [Fact]
    public void Raw_owned_unique_violation_is_a_conflict_but_unrelated_unique_is_not()
    {
        var owned = new PostgresException("fixture", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
            constraintName: "ux_audience_current_group");
        var foreign = new PostgresException("fixture", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
            constraintName: "unrelated_constraint");
        Assert.True(AudienceWriteConflict.IsConflict(owned));
        Assert.True(AudienceWriteConflict.IsConflict(new InvalidOperationException("fixture", owned)));
        Assert.False(AudienceWriteConflict.IsConflict(foreign));
    }

    [Fact]
    public void Exact_provider_timeout_is_distinct_from_conflict_and_cancellation()
    {
        var timedOut = new NpgsqlException("fixture", new TimeoutException("fixture"));
        Assert.True(AudienceWriteConflict.IsReadTimeout(timedOut));
        Assert.True(AudienceWriteConflict.IsReadTimeout(new InvalidOperationException("fixture", timedOut)));
        Assert.True(AudienceWriteConflict.IsReadTimeout(new InvalidOperationException("fixture",
            new DbUpdateException("fixture", timedOut))));
        Assert.False(AudienceWriteConflict.IsConflict(timedOut));
        Assert.False(AudienceWriteConflict.IsReadTimeout(new OperationCanceledException()));
        Assert.False(AudienceWriteConflict.IsReadTimeout(new InvalidOperationException("fixture", new TimeoutException())));
    }

    [Fact]
    public void Non_conflict_failures_are_not_reclassified()
    {
        var unrelated = new PostgresException("fixture", "ERROR", "ERROR", "08006");
        Assert.False(AudienceWriteConflict.IsConflict(new InvalidOperationException("fixture")));
        Assert.False(AudienceWriteConflict.IsConflict(new OperationCanceledException()));
        Assert.False(AudienceWriteConflict.IsConflict(new InvalidOperationException("fixture", new DbUpdateException("fixture", unrelated))));
        Assert.False(AudienceWriteConflict.IsConflict(unrelated));
        Assert.True(AudienceWriteConflict.IsConflict(new DbUpdateConcurrencyException()));
        Assert.True(AudienceWriteConflict.IsConflict(new DbUpdateException("fixture",
            new PostgresException("fixture", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation))));
    }
}
