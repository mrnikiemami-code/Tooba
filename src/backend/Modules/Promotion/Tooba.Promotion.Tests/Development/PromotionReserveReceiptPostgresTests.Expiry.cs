using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Messaging;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.Promotion.Tests.Behavior;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    private sealed class V10Owner(OrderPromotionTerminalAuthority fact) : IOrderPromotionTerminalAuthorityReader
    {
        public Task<OrderPromotionTerminalAuthority?> ReadAsync(OrderPromotionTerminalLookup key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // Immutable fixture evidence, never echo a request to manufacture authority.
            return Task.FromResult<OrderPromotionTerminalAuthority?>(
                key.OperationId == fact.OperationId && key.CheckoutId == fact.CheckoutId
                && (!key.ClaimId.HasValue || key.ClaimId == fact.ClaimId)
                && (!key.IntentId.HasValue || key.IntentId == fact.IntentId)
                && (!key.CartId.HasValue || key.CartId == fact.CartId) ? fact : null);
        }
    }

    // Test-only worker approval scoped independently of the Order expiry barrier.
    private sealed record V10ExpiryScope(CampaignPolicyScope Scope, bool Allowed) : IPromotionExpiryScopeAuthority
    {
        public Task<bool> MaySweepAsync(CampaignPolicyScope scope, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Allowed && scope == Scope);
        }
    }

    private DbContextOptions<PromotionDbContext> V10Options(bool marketplace, params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<PromotionDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, TerminalFixture.Connection(marketplace), PromotionDbContext.Schema, typeof(PromotionDbContext));
        if (interceptors.Length > 0) options.AddInterceptors(interceptors);
        return options.Options;
    }

    private ExpiryResolver V10Resolver(bool marketplace, Scenario f) =>
        new(f.CommerceAccessor.Current!.DatabaseConnectionReference, TerminalFixture.Connection(marketplace));

    private async Task<Scenario> V10ReserveAsync(bool marketplace, int windowSeconds, CancellationToken token)
    {
        var id = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seed = new Scenario(marketplace, 1, identity: id, lastUnit: true);
        long generation;
        await using (var db = TerminalFixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, token);
        var f = new Scenario(marketplace, generation, seed, id, true, acceptedWindowSeconds: windowSeconds);
        await using var writerDb = TerminalFixture.CreateContext(marketplace);
        var writer = new PromotionReserveWriter(writerDb, f.CommerceAccessor, f.StoreAccessor, f.Actor,
            new FixedClock(f.Now), new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]));
        var result = await writer.ReserveAsync(f.Scope,
            f.Proof(f.Request, principalOverride: OrderPromotionClaimAuthorizer.Principal), f.Subject, f.Request,
            _ => Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared), Budget(), token);
        Assert.Null(result.ErrorCode);
        Assert.Equal(PromotionClaimStatus.Reserved, result.Receipt!.Claim!.Status);
        return f;
    }

    private static OrderPromotionTerminalAuthority V10Fact(Scenario f, PromotionTerminalCommand cmd, DateTimeOffset now, bool barrier)
    {
        var operation = cmd.Operation switch
        {
            PromotionClaimOperation.Commit => OrderPromotionTerminalOperation.Commit,
            PromotionClaimOperation.Release => OrderPromotionTerminalOperation.Release,
            _ => OrderPromotionTerminalOperation.Expire
        };
        var reason = cmd.ReleaseReason == PromotionClaimReleaseReason.CheckoutCancelled
            ? OrderPromotionTerminalReason.CheckoutCancelled : OrderPromotionTerminalReason.Unspecified;
        return new(operation, new(f.Scope.DeploymentId, f.Scope.Edition.ToString(), f.Scope.TenantId, f.Scope.StoreId, f.Scope.Market),
            cmd.OperationId, cmd.ClaimId, cmd.CheckoutId, cmd.OrderIntentId, f.Request.CartId, f.Subject.ActorUserId!.Value,
            f.Subject.CustomerId!.Value, 1, f.AcceptedUntil, cmd.OrderId, cmd.OrderEventId, reason,
            "V10-TEST-ONLY-LIFECYCLE", barrier ? "V10-TEST-ONLY-DURABLE-BARRIER" : null,
            now.AddMinutes(-1), now.AddMinutes(1), false);
    }

    private (PromotionTerminalExecutor Executor, PromotionTerminalOwnerAuthority Authority) V10Executor(bool marketplace, Scenario f,
        PromotionTerminalCommand cmd, DateTimeOffset now, bool barrier, bool worker, params IInterceptor[] interceptors)
    {
        var actor = worker ? new User(null) : f.Actor;
        var clock = new FixedClock(now);
        var authority = new PromotionTerminalOwnerAuthority([new V10Owner(V10Fact(f, cmd, now, barrier))],
            f.CommerceAccessor, f.StoreAccessor, actor, clock);
        return (new(V10Options(marketplace, interceptors), V10Resolver(marketplace, f), f.CommerceAccessor, f.StoreAccessor,
            actor, clock, new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]), authority,
            NullLogger<PromotionTerminalExecutor>.Instance), authority);
    }

    private async Task<DateTimeOffset> WaitForExpiryAsync(bool marketplace, DateTimeOffset expiry, CancellationToken token)
    {
        await using var db = TerminalFixture.CreateContext(marketplace);
        while (true)
        {
            var now = (await db.Database.SqlQuery<DateTimeOffset>($"SELECT clock_timestamp() AS \"Value\"").ToArrayAsync(token)).Single();
            if (now >= expiry) return now;
            await Task.Delay(50, token);
        }
    }

    [SkippableTheory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task V10_expiry_barrier_two_sweepers_and_late_commit_never_consume_or_restore_twice(bool marketplace, bool lateCommit)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        // Fresh short AC-accepted window, not a mutation of stored expiry or database clock.
        var f = await V10ReserveAsync(marketplace, 25, token);
        var claimId = f.Request.ClaimId;
        var id = CampaignClaimIntentHash.ExpireOperationId(f.Scope, claimId, 1, Budget(), token);
        var expiry = new PromotionTerminalCommand(PromotionClaimOperation.Expire, id, claimId, f.Request.CheckoutId,
            f.Request.OrderIntentId, 1, null, null, PromotionClaimReleaseReason.Unspecified);
        var target = new PromotionTerminalTarget(f.Scope, f.Subject, f.Request.CartId, f.AcceptedUntil);
        var early = await V10Executor(marketplace, f, expiry, f.Now, true, true).Executor
            .ExecuteAsync(expiry, Budget(), token, target, true);
        Assert.Null(early.Receipt);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, early.ErrorCode);
        var now = await WaitForExpiryAsync(marketplace, f.AcceptedUntil, token);
        if (lateCommit)
        {
            var cmd = new PromotionTerminalCommand(PromotionClaimOperation.Commit, Guid.NewGuid(), claimId, f.Request.CheckoutId,
                f.Request.OrderIntentId, 1, Guid.NewGuid(), Guid.NewGuid(), PromotionClaimReleaseReason.Unspecified);
            var denied = await V10Executor(marketplace, f, cmd, now, false, false).Executor.ExecuteAsync(cmd, Budget(), token);
            Assert.Null(denied.Receipt);
            var allowed = V10Executor(marketplace, f, cmd, now, true, false).Executor;
            var result = await allowed.ExecuteAsync(cmd, Budget(), token);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Stale, result.ErrorCode);
            Assert.Equal(PromotionClaimStatus.Expired, result.Receipt!.Claim!.Status);
            Assert.Equal(result.Receipt, (await allowed.ExecuteAsync(cmd, Budget(), token)).Receipt);
            var competing = await V10Executor(marketplace, f, expiry, now, true, true).Executor
                .ExecuteAsync(expiry, Budget(), token, target, true);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Conflict, competing.ErrorCode);
        }
        else
        {
            PromotionExpiryReaper Reaper(bool barrier, IEnumerable<IPromotionExpiryScopeAuthority>? providers = null)
            {
                var owner = V10Executor(marketplace, f, expiry, now, barrier, true);
                var worker = new User(null);
                return new(new(V10Options(marketplace), V10Resolver(marketplace, f), f.CommerceAccessor, f.StoreAccessor, worker),
                    owner.Executor, owner.Authority, f.CommerceAccessor, f.StoreAccessor, worker,
                    new PromotionExpiryWorkerAuthority(f.CommerceAccessor, f.StoreAccessor, worker),
                    providers ?? [new V10ExpiryScope(f.Scope, true)]);
            }
            foreach (var providers in new IPromotionExpiryScopeAuthority[][]
            {
                [], [new V10ExpiryScope(f.Scope, false)],
                [new V10ExpiryScope(f.Scope with { StoreId = Guid.NewGuid() }, true)],
                [new V10ExpiryScope(f.Scope, true), new V10ExpiryScope(f.Scope, true)]
            })
            {
                var unauthorized = await Reaper(true, providers).SweepAsync(f.Scope, null, 100, Budget(), token);
                Assert.False(unauthorized.Available);
                Assert.Equal(0, unauthorized.Scanned);
                Assert.Equal(0, unauthorized.ConfirmedExpired);
            }
            var denied = await Reaper(false).SweepAsync(f.Scope, null, 100, Budget(), token);
            Assert.Equal(1, denied.Deferred);
            // Both real sweepers see one overdue committed hold while an independent
            // connection owns its claim lock. SKIP LOCKED must leave no terminal receipt.
            await using (var blocker = TerminalFixture.CreateContext(marketplace))
            await using (var tx = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
            {
                await blocker.Database.SqlQuery<Guid>($"""
                    SELECT claim_id AS "Value" FROM promotion.promotion_claims WHERE claim_id={claimId} FOR UPDATE
                    """).ToArrayAsync(token);
                var blocked = await Task.WhenAll(Reaper(true).SweepAsync(f.Scope, null, 100, Budget(), token),
                    Reaper(true).SweepAsync(f.Scope, null, 100, Budget(), token));
                Assert.All(blocked, x => Assert.Equal(1, x.Deferred));
                await tx.CommitAsync(token);
            }
            // A different lock (frozen capacity) cannot be SKIP LOCKED; the real
            // 250ms PostgreSQL lock_timeout must abort and defer, not spin or leave a receipt.
            var lockedCampaign = f.Prepared!.Receipt.Winner.CandidateIds[0].CampaignId;
            await using (var blocker = TerminalFixture.CreateContext(marketplace))
            await using (var tx = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
            {
                await blocker.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
                    SELECT * FROM promotion.promotion_capacity WHERE campaign_id={lockedCampaign}
                    ORDER BY bucket_key COLLATE "C" FOR UPDATE
                    """).AsNoTracking().ToArrayAsync(token);
                Assert.Equal(1, (await Reaper(true).SweepAsync(f.Scope, null, 100, Budget(), token)).Deferred);
                await tx.CommitAsync(token);
            }
            await using (var read = TerminalFixture.CreateContext(marketplace))
                Assert.Equal(0, await read.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == id, token));
            var completed = await Task.WhenAll(Reaper(true).SweepAsync(f.Scope, null, 100, Budget(), token),
                Reaper(true).SweepAsync(f.Scope, null, 100, Budget(), token));
            Assert.True(completed.Sum(x => x.ConfirmedExpired) >= 1);
            var replay = await V10Executor(marketplace, f, expiry, now, true, true).Executor
                .ExecuteAsync(expiry, Budget(), token, target, true);
            Assert.Null(replay.ErrorCode);
            Assert.Equal(PromotionClaimStatus.Expired, replay.Receipt!.Claim!.Status);
        }
        await using var readFinal = TerminalFixture.CreateContext(marketplace);
        var claim = await readFinal.Set<PromotionClaimRow>().SingleAsync(x => x.ClaimId == claimId, token);
        Assert.Equal("expired", claim.Status);
        Assert.Equal(2L, claim.Version);
        Assert.Null(claim.ConsumedOrderId);
        var campaign = f.Prepared!.Receipt.Winner.CandidateIds[0].CampaignId;
        var balances = await readFinal.Set<PromotionCapacityRow>().Where(x => x.CampaignId == campaign).ToArrayAsync(token);
        Assert.Equal(3, balances.Length);
        Assert.All(balances, b => { Assert.Equal(0L, (long)b.Reserved); Assert.Equal(0L, (long)b.Consumed); Assert.Equal(9L, b.Version); });
        Assert.Equal(6, await readFinal.Set<PromotionCapacityMovementRow>().CountAsync(x => x.ClaimId == claimId, token));
        Assert.Equal(2, await readFinal.Set<PromotionOperationReceiptRow>().CountAsync(x => x.ClaimId == claimId, token));
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(f.Scope, Budget(), token);
        var terminalEvent = PromotionClaimEventIdentity.Terminal(ns, claimId, PromotionClaimStatus.Expired, Budget(), token);
        Assert.Equal(1, await readFinal.OutboxMessages.CountAsync(x => x.Id == terminalEvent, token));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task V10_terminal_rollback_then_lost_commit_ack_resolves_primary_exactly_once(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = deadline.Token;
        var f = await V10ReserveAsync(marketplace, 300, token);
        var cmd = new PromotionTerminalCommand(PromotionClaimOperation.Release, Guid.NewGuid(), f.Request.ClaimId,
            f.Request.CheckoutId, f.Request.OrderIntentId, 1, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        var fault = new FailAfterEconomicSave();
        var failed = await V10Executor(marketplace, f, cmd, f.Now, false, false, fault).Executor.ExecuteAsync(cmd, Budget(), token);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, failed.ErrorCode);
        Assert.Equal(1, fault.Hits);
        await using (var read = TerminalFixture.CreateContext(marketplace))
        {
            Assert.Equal("reserved", (await read.Set<PromotionClaimRow>().SingleAsync(x => x.ClaimId == cmd.ClaimId, token)).Status);
            Assert.Equal(3, await read.Set<PromotionCapacityMovementRow>().CountAsync(x => x.ClaimId == cmd.ClaimId, token));
            Assert.Equal(0, await read.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == cmd.OperationId, token));
        }
        // This fault is after actual provider commit (not a physical disconnect during commit).
        // The real executor must recover via fresh primary read, not rerun the economic batch.
        var lost = new LoseCommitAcknowledgement();
        var recovered = await V10Executor(marketplace, f, cmd, f.Now, false, false, lost).Executor.ExecuteAsync(cmd, Budget(), token);
        Assert.Equal(1, lost.Hits);
        Assert.Null(recovered.ErrorCode);
        Assert.Equal(PromotionClaimStatus.Released, recovered.Receipt!.Claim!.Status);
        var replay = await V10Executor(marketplace, f, cmd, f.Now, false, false).Executor.ExecuteAsync(cmd, Budget(), token);
        Assert.Equal(recovered.Receipt, replay.Receipt);
        await using var final = TerminalFixture.CreateContext(marketplace);
        Assert.Equal(6, await final.Set<PromotionCapacityMovementRow>().CountAsync(x => x.ClaimId == cmd.ClaimId, token));
        Assert.Equal(1, await final.OutboxMessages.CountAsync(x => x.Id == recovered.Receipt.EventId, token));
        Assert.Equal(1, await final.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == cmd.OperationId, token));
    }
}
