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
    public async Task Prepare_rolls_back_header_and_first_batch_on_population_divergence_or_cancellation()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        var key = Guid.NewGuid();
        f.Directory.DeniedUserId = Id(201);
        var conflict = await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Preview.PrepareAsync(request, key, expected, DateTimeOffset.MaxValue.AddDays(-1), Ct));
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, conflict.Code);
        await using var r = f.Open();
        Assert.False(await r.Set<AudienceBulkOperation>().AnyAsync(x => x.OperationId == key));
        Assert.False(await r.Set<AudienceBulkStagedCustomer>().AnyAsync(x => x.OperationId == key));
        f.Directory.DeniedUserId = null;
        using var cancellation = new CancellationTokenSource();
        var cancelled = Guid.NewGuid();
        f.Directory.BeforeYield = i => { if (i == 201) cancellation.Cancel(); };
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Preview.PrepareAsync(
                request, cancelled, expected, DateTimeOffset.MaxValue.AddDays(-1), cancellation.Token));
        }
        finally { f.Directory.BeforeYield = null; }
        Assert.False(await r.Set<AudienceBulkOperation>().AnyAsync(x => x.OperationId == cancelled));
        Assert.False(await r.Set<AudienceBulkStagedCustomer>().AnyAsync(x => x.OperationId == cancelled));
        Assert.Empty(await f.Periods(r).ToArrayAsync());
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Commit_rejects_equal_count_population_replacement_and_changed_target()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        f.Directory.DeniedUserId = Id(201);
        f.Directory.ReplacementLastUser = Id(202);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Commit.CommitAsync(identity, 1, Filter, Ct))).Code);
        f.Directory.DeniedUserId = null;
        f.Directory.ReplacementLastUser = null;
        await using (var writer = f.Open())
        {
            var master = await writer.Masters.SingleAsync(x => x.Id == f.Group);
            master.Retire(master.Revision, master.UpdatedAt.AddMinutes(1));
            await writer.SaveChangesAsync();
        }
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Commit.CommitAsync(identity, 1, Filter, Ct))).Code);
        await using var r = f.Open();
        Assert.Equal(0, await f.Periods(r).CountAsync());
        Assert.Equal(0, await f.States(r).CountAsync());
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
        Assert.Equal(AudienceBulkOperationStatus.Prepared, op.Status);
        Assert.Null(op.ChangedCount);
        Assert.Equal(201, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Different_keys_cannot_repeat_membership_mutation_and_fresh_preview_is_noop()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        var first = await f.PrepareAsync(request, expected);
        var second = await f.PrepareAsync(request, expected);
        var receipt = await f.Commit.CommitAsync(first, 1, Filter, Ct);
        Assert.Equal(201, receipt.ChangedCount);
        await using var other = f.Open();
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.CreateCommit(other).CommitAsync(second, 1, Filter, Ct))).Code);
        var fresh = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        Assert.Equal(0, (await f.Commit.CommitAsync(fresh, 1, Filter, Ct)).ChangedCount);
        await using var r = f.Open();
        Assert.Equal(201, await f.Periods(r).CountAsync());
        Assert.Equal(201, await f.States(r).CountAsync(x => x.Revision == 1));
        Assert.Equal(201, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == second.OperationId));
        Assert.Equal(receipt, await f.Commit.CommitAsync(first, 1, Filter, Ct));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Same_key_confirm_race_replays_one_receipt_and_one_history()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        await using var other = f.Open();
        async Task<AudienceBulkReceipt?> Attempt(Func<Task<AudienceBulkReceipt>> work)
        {
            try { return await work(); }
            catch (ContractOperationException ex)
            {
                Assert.Equal(CustomerAudienceErrorCodes.Conflict, ex.Code);
                return null;
            }
        }
        var receipts = await Task.WhenAll(Attempt(() => f.Commit.CommitAsync(identity, 1, Filter, Ct)),
            Attempt(() => f.CreateCommit(other).CommitAsync(identity, 1, Filter, Ct)));
        Assert.Contains(receipts, x => x is not null);
        await using var r = f.Open();
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
        Assert.Equal(2L, op.Revision);
        var receipt = op.ReadReceipt();
        Assert.All(receipts.Where(x => x is not null), x => Assert.Equal(receipt, x));
        Assert.Equal(receipt, await f.CreateCommit(other).CommitAsync(identity, 1, Filter, Ct));
        Assert.Equal(201, await f.Periods(r).CountAsync());
        Assert.Equal(201, await f.States(r).CountAsync(x => x.Revision == 1));
        Assert.Equal(0, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Same_key_changed_intent_or_actor_cannot_replay_terminal_receipt()
    {
        await using var f = await Fixture.CreateAsync(3);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        var identity = await f.PrepareAsync(request, expected);
        var receipt = await f.Commit.CommitAsync(identity, 1, Filter, Ct);
        foreach (var wrong in new[] { identity with { MatchedCount = 4 },
            identity with { ReferenceId = f.OtherGroup }, identity with { Action = AudienceAssignmentAction.RemoveGroup },
            identity with { QueryFingerprint = new string('B', 64) }, identity with { SelectionFingerprint = new string('B', 64) } })
            Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
                f.Commit.CommitAsync(wrong, 1, Filter, Ct))).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Missing, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Commit.CommitAsync(identity with { Actor = Guid.NewGuid() }, 1, Filter, Ct))).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Missing, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Commit.CommitAsync(identity with { Scope = identity.Scope with { Market = "FOREIGN" } }, 1, Filter, Ct))).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Commit.CommitAsync(identity, 1, Filter with { Search = "different-filter" }, Ct))).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, (await Assert.ThrowsAsync<ContractOperationException>(() =>
            f.Preview.PrepareAsync(request with { ReferenceId = f.OtherGroup }, identity.OperationId, expected,
                DateTimeOffset.MaxValue.AddDays(-1), Ct))).Code);
        var replay = await f.Preview.PrepareAsync(request, identity.OperationId, expected, DateTimeOffset.MaxValue.AddDays(-1), Ct);
        Assert.Equal(AudienceBulkOperationStatus.Committed, replay.Status);
        Assert.Equal(receipt, await f.Commit.CommitAsync(identity, 1, Filter, Ct));
        await using var r = f.Open();
        Assert.Equal(3, await f.Periods(r).CountAsync());
        Assert.Equal(3, await f.States(r).CountAsync(x => x.Revision == 1));
    }
}
