using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed partial class AudienceBulkProviderTests
{
    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Cancellation_after_first_real_write_rolls_back_entire_confirmation()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var id = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        using var stop = new CancellationTokenSource();
        var written = false;
        f.Probe.AfterStateWrite = () => { written = true; stop.Cancel(); };
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Commit.CommitAsync(id, 1, Filter, stop.Token));
        }
        finally { f.Probe.AfterStateWrite = null; }
        Assert.True(written);
        await AssertPreparedUntouchedAsync(f, id);
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Deadline_crossing_after_first_write_races_expiry_without_partial_commit()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var id = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        await using var other = f.Open();
        Task? expiry = null;
        f.Probe.AfterStateWrite = () =>
        {
            f.AdvanceClock(TimeSpan.FromHours(1));
            expiry = f.CreateLifecycle(other).ExpireNextAsync(f.Scope, Ct);
        };
        try
        {
            var error = await Assert.ThrowsAsync<ContractOperationException>(() => f.Commit.CommitAsync(id, 1, Filter, Ct));
            Assert.Equal(CustomerAudienceErrorCodes.Conflict, error.Code);
        }
        finally { f.Probe.AfterStateWrite = null; }
        Assert.NotNull(expiry);
        await expiry!;
        await f.Lifecycle.ExpireNextAsync(f.Scope, Ct);
        await using var r = f.Open();
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == id.OperationId);
        Assert.Equal(AudienceBulkOperationStatus.Expired, op.Status);
        Assert.Equal(2L, op.Revision);
        Assert.Null(op.ChangedCount);
        Assert.Equal(0, await f.Periods(r).CountAsync());
        Assert.Equal(0, await f.States(r).CountAsync());
        Assert.Equal(0, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == id.OperationId));
    }

    private static async Task AssertPreparedUntouchedAsync(Fixture f, AudienceBulkIdentity id)
    {
        await using var r = f.Open();
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == id.OperationId);
        Assert.Equal(AudienceBulkOperationStatus.Prepared, op.Status);
        Assert.Null(op.ChangedCount);
        Assert.Equal(1L, op.Revision);
        Assert.Equal(0, await f.States(r).CountAsync());
        Assert.Equal(0, await f.Periods(r).CountAsync());
        Assert.Equal(id.MatchedCount, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == id.OperationId));
    }
}
