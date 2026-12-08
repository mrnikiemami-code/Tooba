using System.Data;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Maintenance;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

// Test-only closure cases for the S08 continuation. They reuse the existing provider fixture
// (same DEV opt-in, unique market, independent SQL assertions) and prove rollback, expiry/race
// terminal outcomes, bounded worker drain/fairness and scale cleanup with measured rounds.
public sealed partial class AudienceBulkProviderTests
{
    private static readonly GridQueryRequest ClosureFilter = new(1, 20, null, [], []);

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Interruption_after_write_begins_rolls_back_everything()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));

        // Acquire the serializable owner row lock the commit must take, then interrupt the
        // blocked commit; the whole transaction must roll back with no terminal receipt.
        await using var blocker = f.Open();
        await using (var tx = await blocker.Database.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            await blocker.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM customer_audience.audience_bulk_operations WHERE operation_id = {identity.OperationId} FOR UPDATE""");
            using var cts = new CancellationTokenSource();
            await using var committing = f.Open();
            var commit = f.CreateCommit(committing).CommitAsync(identity, 1, ClosureFilter, cts.Token);
            await Task.Delay(200);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => commit);
            await tx.RollbackAsync();
        }

        await using var reader = f.Open();
        Assert.Equal(0, await f.Periods(reader).CountAsync());
        Assert.Equal(0, await f.States(reader).CountAsync());
        var op = await reader.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
        Assert.Equal(AudienceBulkOperationStatus.Prepared, op.Status);
        Assert.Null(op.ChangedCount);
        Assert.Equal(201, await reader.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));

    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Expiry_race_with_confirmation_has_one_terminal_outcome()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        f.AdvanceClock(TimeSpan.FromHours(2));

        async Task<string> Attempt(Func<Task> work)
        {
            try { await work(); return "ok"; }
            catch (ContractOperationException ex) { return ex.Code; }
        }
        await RequireNoUnrelatedDueAsync(f, identity.OperationId);
        await using var committing = f.Open();
        var results = await Task.WhenAll(
            Attempt(() => f.CreateCommit(committing).CommitAsync(identity, 1, ClosureFilter, Ct)),
            Attempt(() => f.WorkerLifecycle.ExpireForWorkerAsync(true, Ct)));
        Assert.Contains("ok", results);

        await using var r = f.Open();
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
        Assert.True(op.Status is AudienceBulkOperationStatus.Committed or AudienceBulkOperationStatus.Expired);
        if (op.Status == AudienceBulkOperationStatus.Expired)
        {
            Assert.Null(op.ChangedCount);
            Assert.Equal(0, await f.Periods(r).CountAsync());
        }
        else
        {
            Assert.Equal(201, await f.Periods(r).CountAsync());
        }
        Assert.Equal(0, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Worker_drains_only_owned_tenant_in_bounded_passes()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        f.AdvanceClock(TimeSpan.FromHours(2));

        // Disabled by default: no maintenance flag means the hosted worker is not registered.
        Assert.False(f.Configuration.GetValue<bool>(AudienceBulkExpiryWorker.Section + ":Enabled"));

        await RequireNoUnrelatedDueAsync(f, identity.OperationId);
        var pass = await f.WorkerLifecycle.ExpireForWorkerAsync(true, Ct);
        Assert.NotNull(pass);
        Assert.InRange(pass!.RemovedRows, 1, 2000);
        Assert.True(pass.Transitioned);


        await using var r = f.Open();
        // Terminal header is retained with its matched count; independent confirmation now conflicts.
        Assert.Equal(201, await r.Set<AudienceBulkOperation>().AsNoTracking()
            .Where(x => x.OperationId == identity.OperationId).Select(x => x.MatchedCount).SingleAsync());
        Assert.Equal(AudienceBulkOperationStatus.Expired, await r.Set<AudienceBulkOperation>().AsNoTracking()
            .Where(x => x.OperationId == identity.OperationId).Select(x => x.Status).SingleAsync());
        await using var committing = f.Open();
        await Assert.ThrowsAsync<ContractOperationException>(() => f.CreateCommit(committing).CommitAsync(identity, 1, ClosureFilter, Ct));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Worker_fairness_idle_delay_and_failure_isolation()
    {
        // Idle: no owned due/residue operation returns null (idle-delay path).
        await using var idle = await Fixture.CreateAsync(3);
        await RequireNoUnrelatedDueAsync(idle);
        Assert.Null(await idle.WorkerLifecycle.ExpireForWorkerAsync(true, Ct));

        // Invalid SingleStore context without its tenant is rejected before any database write.
        var wrongCtx = new CommerceContext(new(ToobaEdition.SingleStore, "fixture"), null, new("fixture"), "fixture");
        await using var wrongDb = idle.Open();
        var wrong = new AudienceBulkLifecycleDirectory(wrongDb, idle.GuardForTest, idle.Clock, new CommerceOnly(wrongCtx));
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => wrong.ExpireForWorkerAsync(true, Ct));
        Assert.Equal(CustomerAudienceErrorCodes.Missing, rejected.Code);

        // Saturated backlog progresses without a fixed 5s sleep: one bounded round removes a batch.
        await using var busy = await Fixture.CreateAsync(401);
        var request = busy.Request(AudienceAssignmentAction.AddGroup, busy.Group);
        var identity = await busy.PrepareAsync(request, await busy.Preview.PreviewAsync(request, Ct));
        busy.AdvanceClock(TimeSpan.FromHours(2));
        await RequireNoUnrelatedDueAsync(busy, identity.OperationId);
        var sw = Stopwatch.StartNew();
        var first = await busy.WorkerLifecycle.ExpireForWorkerAsync(true, Ct);
        sw.Stop();
        Assert.NotNull(first);
        Assert.InRange(first!.RemovedRows, 1, 2000);
        Assert.True(sw.ElapsedMilliseconds < 5000, "bounded round must not sleep a fixed 5s");
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Scale_cleanup_drains_15000_and_500000_with_measured_rounds()
    {
        foreach (var count in new[] { 15000, 500000 })
        {
            await using var f = await Fixture.CreateAsync(count);
            var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
            var identity = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
            f.AdvanceClock(TimeSpan.FromHours(2));
            await RequireNoUnrelatedDueAsync(f, identity.OperationId);

            var sw = Stopwatch.StartNew();
            long removed = 0;
            var rounds = 0;
            var transitions = 0;
            while (true)
            {
                var r = await f.WorkerLifecycle.ExpireForWorkerAsync(true, Ct);
                rounds++;
                if (r is null) break;
                Assert.InRange(r.RemovedRows, 0, 2000);
                if (r.Transitioned) transitions++;
                removed += r.RemovedRows;
                Assert.True(rounds < 20 * (count / 2000 + 2), "drain must terminate in bounded rounds");
            }
            sw.Stop();
            Assert.Equal(count, removed);
            Assert.Equal(1, transitions);
            output.WriteLine($"cleanup {count}: rounds={rounds} removed={removed} elapsed={sw.ElapsedMilliseconds}ms");

            await using var r2 = f.Open();
            var op = await r2.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
            Assert.Equal(AudienceBulkOperationStatus.Expired, op.Status);
            Assert.Equal(count, op.MatchedCount);
            Assert.Equal(0, await r2.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
            Assert.Equal(0, await f.Periods(r2).CountAsync());
        }
    }

    private static async Task RequireNoUnrelatedDueAsync(Fixture f, params Guid[] allowed)
    {
        await using var r = f.Open();
        var tenant = f.Scope.TenantId ?? "";
        var now = f.Clock.UtcNow;
        var rows = r.Set<AudienceBulkStagedCustomer>();
        Assert.False(await r.Set<AudienceBulkOperation>().AnyAsync(x => x.TenantKey == tenant &&
            !allowed.Contains(x.OperationId) &&
            ((x.Status == AudienceBulkOperationStatus.Prepared && x.ExpiresAt <= now) ||
             (x.Status == AudienceBulkOperationStatus.Expired && rows.Any(row => row.OperationId == x.OperationId)))),
            "Unrelated due operation; tenant-wide fixture must not run.");
    }

    private sealed class CommerceOnly(CommerceContext current) : ICurrentCommerceContext
    {
        public CommerceContext? Current => current;
    }
}
