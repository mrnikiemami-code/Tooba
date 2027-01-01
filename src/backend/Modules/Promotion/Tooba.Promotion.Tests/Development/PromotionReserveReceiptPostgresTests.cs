using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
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
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

/// <summary>V09 receipt transaction protocol on real PostgreSQL, using exact test-only owner capabilities.
/// Does not assert a commercial approval or the positive allocation/capacity writer (covered separately).</summary>
[Collection("PromotionV09Postgres")]
public sealed partial class PromotionReserveReceiptPostgresTests(PromotionV09PostgresFixture fixture)
{
    private PromotionV09PostgresFixture TerminalFixture => fixture;
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => UserId.HasValue;
    }

    private sealed class Scenario
    {
        internal readonly DateTimeOffset Now = Truncate(DateTimeOffset.UtcNow);
        internal readonly Commerce CommerceAccessor;
        internal readonly Store StoreAccessor;
        internal readonly User Actor;
        internal readonly CampaignPolicyScope Scope;
        internal readonly CampaignPlanSubject Subject = new(Guid.NewGuid(), Guid.NewGuid(), null);
        internal readonly ReservePromotionClaimRequest Request = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 7, 1, new string('a', 64), 3, new(new("IRR", Guid.NewGuid()), 12, []));
        internal readonly PromotionReservePreparedPlan? Prepared;
        internal readonly CampaignRewardSnapshot? Snapshot;
        internal DateTimeOffset AcceptedFrom => Prepared?.Receipt.Header.AcceptedFrom ?? Now.AddMinutes(-1);
        internal DateTimeOffset AcceptedUntil => Prepared?.Receipt.Header.AcceptedUntil ?? Now.AddMinutes(5);
        internal Scenario(bool marketplace, long? acceptedGeneration = null,
            Scenario? shared = null, CampaignRewardShippingCreditPolicyTests.V09Identity? identity = null, bool lastUnit = false,
            Scenario? sameCheckout = null, int acceptedWindowSeconds = 300,
            (Guid TokenId, Guid ReferenceId)? coupon = null)
        {
            var route = new ConnectionReference(marketplace ? "v09-marketplace" : "v09-single-store");
            var edition = marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore;
            TenantContext? tenant = marketplace ? null : new(new TenantId("v09-tenant"), TenantStatus.Active, route,
                null, null, null, "v09.invalid", null);
            var context = new CommerceContext(new(edition, "v09-test-only"), tenant, route, "v09-fixture");
            Scope = new(context.Edition.DeploymentId, edition, tenant?.TenantId.Value, Guid.NewGuid(), "IR");
            CommerceAccessor = new(context);
            StoreAccessor = new(new StoreCommerceContext("IR", "IRR", "Marketplace")
            {
                MerchandisingStoreId = Scope.StoreId, AllowedMarkets = ["IR"]
            });
            if (shared is not null)
            {
                Now = shared.Now;
                Scope = shared.Scope;
                CommerceAccessor = shared.CommerceAccessor;
                StoreAccessor = shared.StoreAccessor;
            }
            if (sameCheckout is not null)
            {
                Subject = sameCheckout.Subject;
                Request = Request with { CartId = sameCheckout.Request.CartId, CheckoutId = sameCheckout.Request.CheckoutId,
                    OrderIntentId = sameCheckout.Request.OrderIntentId };
            }
            Actor = new(Subject.ActorUserId);
            if (acceptedGeneration.HasValue)
            {
                var payment = Guid.NewGuid();
                CampaignRewardSnapshot? snapshot = null;
                Prepared = CampaignRewardShippingCreditPolicyTests.PrepareV09Fence(Scope, Subject,
                    Request.CartId, Request.CheckoutId, Request.OrderIntentId, payment, acceptedGeneration.Value, Now,
                    identity, lastUnit, lastUnit || coupon is not null ? x => snapshot = x : null, acceptedWindowSeconds, coupon);
                Snapshot = snapshot;
                var plan = Prepared.Receipt;
                Request = Request with
                {
                    CartVersion = plan.Header.CartVersion,
                    AcceptedPlanFingerprint = plan.Hashes.PlanFingerprint,
                    PolicyVersion = plan.Header.Policy.Version,
                    Selections = new(new("IRR", payment), 5, [], coupon?.ReferenceId)
                };
            }
        }

        internal PromotionReserveReceiptStore StoreFor(PromotionDbContext db, DateTimeOffset? now = null) =>
            new(db, CommerceAccessor, StoreAccessor, Actor, new FixedClock(now ?? Now));

        internal PromotionClaimAuthorization Proof(ReservePromotionClaimRequest input, bool replayOnly = false,
            DateTimeOffset? observedAt = null, string? principalOverride = null)
        {
            var observed = observedAt ?? Now;
            var principal = principalOverride ?? "v09-test-only-order";
            var digest = CampaignClaimIntentHash.Reserve(Scope, principal, Subject, input, Budget(), default);
            return new(PromotionClaimOperation.Reserve, CommerceAccessor.Current!, Scope.StoreId, input.OperationId,
                input.CheckoutId, input.ClaimId, input.CartId, input.OrderIntentId, null, null,
                Subject.ActorUserId, principal, "v09-test-only-authority", observed.AddMinutes(-1),
                !replayOnly && AcceptedUntil < observed.AddMinutes(1) ? AcceptedUntil : observed.AddMinutes(1),
                new(Subject.CustomerId, digest, Prepared?.Receipt.Header.Policy.Fingerprint ?? new string('e', 64),
                    Prepared?.Receipt.Hashes.PlanId ?? new string('f', 64), Prepared?.Receipt.Header.Generation ?? 1, "IRR", 0,
                    AcceptedFrom, AcceptedUntil, replayOnly, "v09-test-only-acceptance"));
        }

        internal PromotionReserveReceiptStore.Key Bind(PromotionReserveReceiptStore store, ReservePromotionClaimRequest? input = null,
            bool replayOnly = false, DateTimeOffset? observedAt = null)
        {
            var request = input ?? Request;
            var key = store.Bind(Scope, Proof(request, replayOnly, observedAt), Subject, request, Budget(), default);
            Assert.NotNull(key);
            return key!;
        }

        internal PromotionClaimReceipt Reject() => new(Request.OperationId, Request.ClaimId, null, null,
            PromotionErrorCodes.CheckoutV2Capacity);

        private static DateTimeOffset Truncate(DateTimeOffset value) =>
            new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
    }

    private static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));
    private void RequireContainer() =>
        Skip.If(!fixture.Enabled, "V09 requires explicit disposable Testcontainers opt-in (TOOBA_S14_V09_CONTAINER=CONFIRMED).");

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Concurrent_exact_receipt_claim_waits_then_replays_the_one_finalized_result(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(marketplace);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        // Explicitly distinct connections. Use pg_blocking_pids in the isolated provider to
        // observe actual wait on the unique operation row instead of inferring it from a sleep.
        await using var a = fixture.CreateContext(marketplace);
        await using var b = fixture.CreateContext(marketplace);
        await a.Database.OpenConnectionAsync(token);
        await b.Database.OpenConnectionAsync(token);
        var pidA = ((NpgsqlConnection)a.Database.GetDbConnection()).ProcessID;
        var pidB = ((NpgsqlConnection)b.Database.GetDbConnection()).ProcessID;
        Assert.NotEqual(pidA, pidB);
        var storeA = f.StoreFor(a); var storeB = f.StoreFor(b);
        var keyA = f.Bind(storeA); var keyB = f.Bind(storeB);
        await using var txA = await a.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await using var txB = await b.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var first = await storeA.AcquireAsync(keyA, token);
        Assert.Equal(ReserveReceiptDisposition.Acquired, first.Disposition);
        Assert.NotNull(first.Acquisition);
        var competing = storeB.AcquireAsync(keyB, token);
        try
        {
            await WaitForBlockAsync(marketplace, pidB, pidA, token);
            Assert.False(competing.IsCompleted);
            Assert.True(await storeA.FinalizeAsync(first.Acquisition!, f.Reject(), token));
            await txA.CommitAsync(token);
            var replay = await competing;
            Assert.Equal(ReserveReceiptDisposition.Replay, replay.Disposition);
            Assert.Equal(f.Reject(), PromotionReserveReceiptStore.Decode(keyB, replay.Stored!));
            await txB.RollbackAsync(token);
            await AssertReceiptCountAsync(marketplace, f, 1, token);
        }
        finally
        {
            // Never dispose a context with a concurrent provider command in progress.
            if (!competing.IsCompleted)
            {
                deadline.Cancel();
                try { await competing; } catch (OperationCanceledException) { }
            }
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deferred_pending_guard_and_explicit_rollback_leave_same_operation_retryable(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(marketplace);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        await using (var db = fixture.CreateContext(marketplace))
        {
            var store = f.StoreFor(db);
            var key = f.Bind(store);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            Assert.Equal(ReserveReceiptDisposition.Acquired, (await store.AcquireAsync(key, token)).Disposition);
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => tx.CommitAsync(token));
            Assert.Equal(PostgresErrorCodes.CheckViolation, Postgres(failure)?.SqlState);
            Assert.Contains("Pending economic operation receipt", Postgres(failure)!.MessageText);
        }
        await AssertReceiptCountAsync(marketplace, f, 0, token);
        await using (var db = fixture.CreateContext(marketplace))
        {
            var store = f.StoreFor(db);
            var key = f.Bind(store);
            Assert.Equal(ReserveReceiptDisposition.Missing, (await store.LookupPrimaryAsync(key, token)).Disposition);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            var acquired = await store.AcquireAsync(key, token);
            Assert.Equal(ReserveReceiptDisposition.Acquired, acquired.Disposition);
            Assert.True(await store.FinalizeAsync(acquired.Acquisition!, f.Reject(), token));
            // Even a finalized row must disappear if the owning transaction rolls back.
            await tx.RollbackAsync(token);
        }
        await AssertReceiptCountAsync(marketplace, f, 0, token);
        await RecordRejectionAsync(marketplace, f, token);
        await AssertReceiptCountAsync(marketplace, f, 1, token);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Finalized_receipt_is_immutable_changed_intent_conflicts_and_expired_replay_never_prepares(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(marketplace);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        await RecordRejectionAsync(marketplace, f, token);
        await using (var db = fixture.CreateContext(marketplace))
        {
            var store = f.StoreFor(db);
            var changed = f.Request with { CartVersion = f.Request.CartVersion + 1 };
            var key = f.Bind(store, changed);
            Assert.Equal(ReserveReceiptDisposition.Conflict, (await store.LookupPrimaryAsync(key, token)).Disposition);
        }

        // These negative SQL probes run only on the container constructed by this fixture.
        // No disable-trigger, reset, mutation of durable evidence or cleanup via deletion.
        foreach (var delete in new[] { false, true })
        {
            await using var db = fixture.CreateContext(marketplace);
            var key = f.Bind(f.StoreFor(db));
            var failure = await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                if (delete)
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE FROM promotion.promotion_operation_receipts
                        WHERE trusted_namespace={key.Namespace} AND principal_scope={key.Principal} AND operation_id={key.OperationId}
                        """, token);
                else
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE promotion.promotion_operation_receipts SET result_code='changed'
                        WHERE trusted_namespace={key.Namespace} AND principal_scope={key.Principal} AND operation_id={key.OperationId}
                        """, token);
            });
            Assert.Equal(PostgresErrorCodes.CheckViolation, Postgres(failure)?.SqlState);
        }

        // Simulate lost application response AFTER real durable commit; a fresh writer recovers
        // the original rejection with a replay-only owner capability and no fresh calculation.
        // This is not transport-level "connection interrupted during COMMIT" evidence.
        var expired = f.AcceptedUntil.AddSeconds(1);
        await using (var db = fixture.CreateContext(marketplace))
        {
            var writer = new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor,
                f.Actor, new FixedClock(expired), null!);
            var result = await writer.ReserveAsync(f.Scope, f.Proof(f.Request, true, expired), f.Subject,
                f.Request, _ => throw new InvalidOperationException("Replay must not evaluate facts."), Budget(), token);
            Assert.Equal(f.Reject(), result.Receipt);
            Assert.Equal(f.Reject().RejectionCode, result.ErrorCode);
            var absent = f.Request with { OperationId = Guid.NewGuid() };
            var unknown = await writer.ReserveAsync(f.Scope, f.Proof(absent, true, expired), f.Subject,
                absent, _ => throw new InvalidOperationException("Expired missing receipt cannot create a hold."), Budget(), token);
            Assert.Null(unknown.Receipt);
            Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, unknown.ErrorCode);
        }
        await AssertReceiptCountAsync(marketplace, f, 1, token);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Actual_writer_persists_stale_generation_once_without_economic_effects(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        long generation;
        await using (var db = fixture.CreateContext(marketplace))
        {
            generation = await db.Database.SqlQuery<long>($"""
                SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1
                """).SingleAsync(token);
        }
        var f = new Scenario(marketplace, generation, identity: CampaignRewardShippingCreditPolicyTests.V09Identity.Create());
        Assert.NotNull(f.Prepared);
        await using (var change = fixture.CreateContext(marketplace))
        {
            // Deliberately advance just the local version in this disposable database.
            // This probes writer fencing, not the authoring/publication path.
            Assert.Equal(1, await change.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_generation SET version=version+1
                WHERE id=1 AND version={generation}
                """, token));
        }

        var prepared = 0;
        var expected = new PromotionClaimReceipt(f.Request.OperationId, f.Request.ClaimId, null, null,
            PromotionErrorCodes.CheckoutV2Stale);
        await using (var db = fixture.CreateContext(marketplace))
        {
            var writer = new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor,
                f.Actor, new FixedClock(f.Now), null!);
            var result = await writer.ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request,
                _ => { prepared++; return Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared); }, Budget(), token);
            Assert.Equal(expected, result.Receipt);
            Assert.Equal(expected.RejectionCode, result.ErrorCode);
            Assert.Equal(1, prepared);
        }
        // A fresh independent writer must return the *durable* stale result, not recompute it.
        await using (var db = fixture.CreateContext(marketplace))
        {
            var writer = new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor,
                f.Actor, new FixedClock(f.Now), null!);
            var result = await writer.ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request,
                _ => throw new InvalidOperationException("Exact replay must not revalidate."), Budget(), token);
            Assert.Equal(expected, result.Receipt);
            Assert.Equal(expected.RejectionCode, result.ErrorCode);
        }
        await AssertReceiptCountAsync(marketplace, f, 1, token);
        // The only allowed persisted effect is the rejection receipt.
        await using var read = fixture.CreateContext(marketplace);
        var winner = Assert.Single(f.Prepared!.Receipt.Winner.CandidateIds);
        Assert.False(await read.Set<PromotionCapacityRow>().AnyAsync(x => x.CampaignId == winner.CampaignId, token));
        Assert.False(await read.Set<PromotionClaimAllocationRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
        Assert.False(await read.Set<PromotionClaimDemandRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
        Assert.False(await read.Set<PromotionClaimCampaignRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Actual_concurrent_writers_compete_for_last_campaign_order_and_record_exactly_one_hold(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var identity = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seed = new Scenario(marketplace, 1, identity: identity, lastUnit: true);
        long generation;
        await using (var db = fixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, token);
        var a = new Scenario(marketplace, generation, seed, identity, true);
        var b = new Scenario(marketplace, generation, seed, identity, true);
        Assert.NotEqual(a.Request.CheckoutId, b.Request.CheckoutId);
        Assert.Equal(a.Prepared!.Receipt.LocalFence.Publications.ToArray(), b.Prepared!.Receipt.LocalFence.Publications.ToArray());
        Assert.Equal(a.Prepared.Receipt.LocalFence.Buckets.ToArray(), b.Prepared.Receipt.LocalFence.Buckets.ToArray());

        // Hold all three bucket locks from an independent connection. Observe writers waiting
        // on PostgreSQL itself; a timing-only test would not establish actual contention.
        await using var blocker = fixture.CreateContext(marketplace);
        await using var dbA = fixture.CreateContext(marketplace);
        await using var dbB = fixture.CreateContext(marketplace);
        await using var duplicateDb = fixture.CreateContext(marketplace);
        await blocker.Database.OpenConnectionAsync(token);
        await dbA.Database.OpenConnectionAsync(token);
        await dbB.Database.OpenConnectionAsync(token);
        await duplicateDb.Database.OpenConnectionAsync(token);
        int Pid(PromotionDbContext db) => ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        await using var locks = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var locked = await blocker.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_capacity WHERE campaign_id={identity.CampaignId}
            ORDER BY bucket_key COLLATE "C" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        Assert.Equal(3, locked.Length);
        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        Task<PromotionReserveWriteResult> Run(PromotionDbContext db, Scenario f) =>
            new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(f.Now), serializer)
                .ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request,
                    _ => Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared), Budget(), token);
        var first = Run(dbA, a);
        Task<PromotionReserveWriteResult>? second = null;
        Task<PromotionReserveWriteResult>? duplicate = null;
        PromotionReserveWriteResult[] results;
        try
        {
            await WaitForBlockAsync(marketplace, Pid(dbA), Pid(blocker), token);
            // The third writer repeats A's exact operation while A owns its pending receipt.
            duplicate = Run(duplicateDb, a);
            await WaitForBlockAsync(marketplace, Pid(duplicateDb), Pid(dbA), token);
            second = Run(dbB, b);
            await WaitForBlockAsync(marketplace, Pid(dbB), Pid(blocker), token, Pid(dbA));
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            Assert.False(duplicate.IsCompleted);
            await locks.CommitAsync(token);
            results = await Task.WhenAll(first, second);
            var repeated = await duplicate;
            Assert.Equal(results[0].Receipt, repeated.Receipt);
            Assert.Equal(results[0].ErrorCode, repeated.ErrorCode);
        }
        finally
        {
            if (!first.IsCompleted || second is { IsCompleted: false } || duplicate is { IsCompleted: false })
            {
                deadline.Cancel();
                try { await first; } catch (OperationCanceledException) { }
                if (second is not null)
                    try { await second; } catch (OperationCanceledException) { }
                if (duplicate is not null)
                    try { await duplicate; } catch (OperationCanceledException) { }
            }
        }
        var success = Assert.Single(results.Where(r => r.Receipt?.Claim is not null));
        var stale = Assert.Single(results.Where(r => r.ErrorCode == PromotionErrorCodes.CheckoutV2Stale));
        Assert.Null(success.ErrorCode);
        Assert.NotNull(stale.Receipt);
        var winner = success.Receipt!.OperationId == a.Request.OperationId ? a : b;
        var loser = ReferenceEquals(winner, a) ? b : a;
        Assert.Equal(winner.Request.ClaimId, success.Receipt.ClaimId);
        Assert.Equal(loser.Request.ClaimId, stale.Receipt!.ClaimId);
        // The loser used the previous exact balance version; a new acceptance is required.
        // It must never silently switch campaign, reprice or exceed the one-order limit.
        await using var read = fixture.CreateContext(marketplace);
        var rows = await read.Set<PromotionCapacityRow>().AsNoTracking().Where(x => x.CampaignId == identity.CampaignId).ToArrayAsync(token);
        Assert.Equal(3, rows.Length);
        foreach (var row in rows)
        {
            Assert.Equal(0, (long)row.Consumed);
            Assert.Equal(8L, row.Version);
            Assert.Equal(row.Kind == (int)CampaignSelectedMovementKind.OrderCount ? 1L : 150_000L, (long)row.Reserved);
        }
        var claimId = winner.Request.ClaimId;
        var claim = await read.Set<PromotionClaimRow>().AsNoTracking().SingleAsync(x => x.ClaimId == claimId, token);
        Assert.Equal("reserved", claim.Status);
        Assert.Equal(1L, claim.Version);
        Assert.Equal(1, await read.Set<PromotionClaimCampaignRow>().CountAsync(x => x.ClaimId == claimId, token));
        var allocations = await read.Set<PromotionClaimAllocationRow>().AsNoTracking().Where(x => x.ClaimId == claimId).ToArrayAsync(token);
        Assert.Single(allocations.Where(x => x.RowKind == "award"));
        Assert.Single(allocations.Where(x => x.RowKind == "share"));
        Assert.Equal(3, await read.Set<PromotionClaimDemandRow>().CountAsync(x => x.ClaimId == claimId, token));
        var movements = await read.Set<PromotionCapacityMovementRow>().AsNoTracking().Where(x => x.ClaimId == claimId).ToArrayAsync(token);
        Assert.Equal(3, movements.Length);
        Assert.All(movements, x => Assert.Equal(winner.Request.OperationId, x.OperationId));
        Assert.Equal(1, await read.OutboxMessages.CountAsync(x => x.Id == success.Receipt.EventId, token));
        Assert.Equal(1, await read.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == winner.Request.OperationId, token));
        await AssertReceiptCountAsync(marketplace, loser, 1, token);
        // Success must replay from an independent new context with no owner revalidation.
        await using var replayDb = fixture.CreateContext(marketplace);
        var replayWriter = new PromotionReserveWriter(replayDb, winner.CommerceAccessor, winner.StoreAccessor,
            winner.Actor, new FixedClock(winner.Now), serializer);
        var replay = await replayWriter.ReserveAsync(winner.Scope, winner.Proof(winner.Request), winner.Subject,
            winner.Request, _ => throw new InvalidOperationException("Successful exact replay must not prepare."),
            Budget(), token);
        Assert.Equal(success.Receipt, replay.Receipt);
        Assert.Equal(1, await read.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == winner.Request.OperationId, token));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Different_operations_same_absent_checkout_rollback_losing_unique_index_race(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var idsA = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var idsB = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seedA = new Scenario(marketplace, 1, identity: idsA, lastUnit: true);
        var seedB = new Scenario(marketplace, 1, seedA, idsB, true);
        await using (var db = fixture.CreateContext(marketplace))
            await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seedA.Prepared!, seedA.Snapshot!, token);
        long generation;
        await using (var db = fixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seedB.Prepared!, seedB.Snapshot!, token);
        var a = new Scenario(marketplace, generation, seedA, idsA, true);
        var b = new Scenario(marketplace, generation, seedA, idsB, true, sameCheckout: a);
        Assert.Equal(a.Request.CheckoutId, b.Request.CheckoutId);
        Assert.Equal(a.Request.OrderIntentId, b.Request.OrderIntentId);
        Assert.Equal(a.Subject, b.Subject);
        Assert.NotEqual(a.Request.OperationId, b.Request.OperationId);
        Assert.NotEqual(a.Request.ClaimId, b.Request.ClaimId);
        // These are intentionally different test-only accepted plans for the same checkout.
        // Production owner authorization must prevent contradictory acceptances. Different
        // campaigns isolate the DB uniqueness race from contention on a shared capacity bucket.
        await using var blocker = fixture.CreateContext(marketplace);
        await using var dbA = fixture.CreateContext(marketplace);
        await using var dbB = fixture.CreateContext(marketplace);
        await blocker.Database.OpenConnectionAsync(token);
        await dbA.Database.OpenConnectionAsync(token);
        await dbB.Database.OpenConnectionAsync(token);
        int Pid(PromotionDbContext db) => ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var campaigns = new[] { idsA.CampaignId, idsB.CampaignId };
        await using var locks = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var locked = await blocker.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_capacity WHERE campaign_id=ANY({campaigns})
            ORDER BY bucket_key COLLATE "C" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        Assert.Equal(6, locked.Length);
        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        Task<PromotionReserveWriteResult> Run(PromotionDbContext db, Scenario f) =>
            new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(f.Now), serializer)
                .ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request,
                    _ => Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared), Budget(), token);
        var first = Run(dbA, a);
        var second = Run(dbB, b);
        PromotionReserveWriteResult[] results;
        try
        {
            // Both writers already passed their initially absent checkout/claim lookup:
            // these waits are on two disjoint sets of capacity rows, not the claim index.
            await WaitForBlockAsync(marketplace, Pid(dbA), Pid(blocker), token);
            await WaitForBlockAsync(marketplace, Pid(dbB), Pid(blocker), token);
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            await locks.CommitAsync(token);
            results = await Task.WhenAll(first, second);
        }
        finally
        {
            if (!first.IsCompleted || !second.IsCompleted)
            {
                deadline.Cancel();
                try { await first; } catch (OperationCanceledException) { }
                try { await second; } catch (OperationCanceledException) { }
            }
        }
        var success = Assert.Single(results.Where(x => x.Receipt?.Claim is not null));
        var conflict = Assert.Single(results.Where(x => x.ErrorCode == PromotionErrorCodes.CheckoutV2Conflict));
        Assert.Null(success.ErrorCode);
        Assert.NotNull(conflict.Receipt);
        var winner = success.Receipt!.OperationId == a.Request.OperationId ? a : b;
        var loser = ReferenceEquals(winner, a) ? b : a;
        var winnerId = Assert.Single(winner.Prepared!.Receipt.Winner.CandidateIds).CampaignId;
        var loserId = Assert.Single(loser.Prepared!.Receipt.Winner.CandidateIds).CampaignId;
        Assert.Equal(loser.Request.ClaimId, conflict.Receipt!.ClaimId);
        await using var read = fixture.CreateContext(marketplace);
        Assert.Equal(1, await read.Set<PromotionClaimRow>().CountAsync(x => x.CheckoutId == a.Request.CheckoutId, token));
        Assert.Equal(1, await read.Set<PromotionClaimRow>().CountAsync(x => x.OrderIntentId == a.Request.OrderIntentId, token));
        var capacity = await read.Set<PromotionCapacityRow>().AsNoTracking().Where(x => campaigns.Contains(x.CampaignId)).ToArrayAsync(token);
        Assert.Equal(6, capacity.Length);
        Assert.All(capacity.Where(x => x.CampaignId == winnerId), x =>
        {
            Assert.Equal(8L, x.Version);
            Assert.Equal(x.Kind == (int)CampaignSelectedMovementKind.OrderCount ? 1L : 150_000L, (long)x.Reserved);
        });
        Assert.All(capacity.Where(x => x.CampaignId == loserId), x =>
        {
            Assert.Equal(7L, x.Version);
            Assert.Equal(0L, (long)x.Reserved);
            Assert.Equal(0L, (long)x.Consumed);
        });
        Assert.Equal(3, await read.Set<PromotionCapacityMovementRow>().CountAsync(x => x.OperationId == winner.Request.OperationId, token));
        Assert.Equal(1, await read.OutboxMessages.CountAsync(x => x.Id == success.Receipt.EventId, token));
        Assert.Equal(1, await read.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == winner.Request.OperationId, token));
        Assert.False(await read.Set<PromotionClaimCampaignRow>().AnyAsync(x => x.ClaimId == loser.Request.ClaimId, token));
        Assert.False(await read.Set<PromotionClaimAllocationRow>().AnyAsync(x => x.ClaimId == loser.Request.ClaimId, token));
        Assert.False(await read.Set<PromotionClaimDemandRow>().AnyAsync(x => x.ClaimId == loser.Request.ClaimId, token));
        await AssertReceiptCountAsync(marketplace, loser, 1, token);
    }

    // Bound to a single isolated test context, not a production fail point.
    private sealed class FailAfterEconomicSave : SaveChangesInterceptor
    {
        internal int Hits { get; private set; }
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            Hits++;
            Assert.True(result > 0); // provider returned after completing the actual SQL batch
            throw new DbUpdateException("TEST-ONLY-V09: fault after economic SaveChanges, before receipt finalization.");
        }
    }

    private sealed class LoseCommitAcknowledgement : DbTransactionInterceptor
    {
        internal int Hits { get; private set; }
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Hits++;
            throw new NpgsqlException("TEST-ONLY-V09: acknowledgement lost after provider COMMIT.");
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Actual_writer_rolls_back_every_effect_then_same_operation_recovers_unknown_commit_and_rejects_second_checkout_hold(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var identity = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seed = new Scenario(marketplace, 1, identity: identity, lastUnit: true);
        long generation;
        await using (var db = fixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, token);
        var f = new Scenario(marketplace, generation, seed, identity, true);
        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        PromotionReserveWriter Writer(PromotionDbContext db, DateTimeOffset? now = null) =>
            new(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(now ?? f.Now), serializer);
        Task<PromotionReservePreparedPlan?> Prepare(CancellationToken _) =>
            Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared);

        var fault = new FailAfterEconomicSave();
        await using (var db = fixture.CreateContext(marketplace, fault))
        {
            var result = await Writer(db).ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request, Prepare, Budget(), token);
            Assert.Null(result.Receipt);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, result.ErrorCode);
            Assert.Equal(1, fault.Hits);
        }
        await AssertReceiptCountAsync(marketplace, f, 0, token);
        await using (var read = fixture.CreateContext(marketplace))
        {
            var balances = await read.Set<PromotionCapacityRow>().AsNoTracking().Where(x => x.CampaignId == identity.CampaignId).ToArrayAsync(token);
            Assert.Equal(3, balances.Length);
            Assert.All(balances, x => { Assert.Equal(0L, (long)x.Reserved); Assert.Equal(0L, (long)x.Consumed); Assert.Equal(7L, x.Version); });
            Assert.False(await read.Set<PromotionClaimCampaignRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
            Assert.False(await read.Set<PromotionClaimAllocationRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
            Assert.False(await read.Set<PromotionClaimAllocationManifestRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
            Assert.False(await read.Set<PromotionClaimDemandRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
        }

        // Same operation and fixed acceptance, not new economic intent. A provider-commit
        // interceptor discards the acknowledgement after actual PostgreSQL COMMIT. This
        // exercises the real writer catch/primary recovery, not a TCP-disconnect simulation.
        var lost = new LoseCommitAcknowledgement();
        await using (var db = fixture.CreateContext(marketplace, lost))
        {
            var result = await Writer(db).ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request, Prepare, Budget(), token);
            Assert.Null(result.Receipt);
            Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, result.ErrorCode);
            Assert.Equal(1, lost.Hits);
        }

        // Primary receipt lookup after expiry must use authenticated replay-only intent
        // and must not call preparation or acquire any capacity locks again.
        var expired = f.AcceptedUntil.AddSeconds(1);
        PromotionClaimReceipt receipt;
        await using (var db = fixture.CreateContext(marketplace))
        {
            var result = await Writer(db, expired).ReserveAsync(f.Scope, f.Proof(f.Request, true, expired),
                f.Subject, f.Request, _ => throw new InvalidOperationException("Unknown commit recovery cannot prepare."),
                Budget(), token);
            Assert.Null(result.ErrorCode);
            receipt = Assert.IsType<PromotionClaimReceipt>(result.Receipt);
            Assert.NotNull(receipt.Claim);
            Assert.Equal(f.Request.ClaimId, receipt.ClaimId);
        }
        // Real primary H1 recovery after lost commit acknowledgement, with the
        // exact original positive receipt and independently durable manifest.
        await using (var primary = fixture.CreateContext(marketplace))
        {
            var store = f.StoreFor(primary);
            var key = f.Bind(store, replayOnly: true);
            var h1 = Assert.IsType<PromotionClaimAllocationsSnapshot>(await new PromotionClaimAllocationPrimaryReader(
                primary, store).ReadAsync(key, Budget(), token));
            Assert.Equal(receipt, h1.OriginalReserveReceipt);
            Assert.Equal(PromotionClaimStatus.Reserved, h1.CurrentClaim.Status);
            var award = Assert.Single(h1.Awards);
            Assert.Equal(PromotionClaimAllocationDimension.Shipping, award.Dimension);
            Assert.Equal(150_000L, award.AmountMinor);
            var stored = await primary.Set<PromotionClaimAllocationManifestRow>().AsNoTracking()
                .SingleAsync(x => x.ClaimId == f.Request.ClaimId, token);
            Assert.Equal(h1.SnapshotFingerprint, stored.Fingerprint);
            Assert.Equal(2, stored.RowCount);
            Assert.Equal(receipt.EventId, stored.ReservedEventId);
        }
        await using (var immutable = fixture.CreateContext(marketplace))
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => immutable.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_claim_allocation_manifests SET fingerprint = fingerprint
                WHERE claim_id = {f.Request.ClaimId}
                """, token));
            Assert.Equal(PostgresErrorCodes.CheckViolation, Postgres(failure)?.SqlState);
        }
        // A different positive receipt for the same existing claim cannot commit
        // without its own original manifest (which is unique and immutable).
        await using (var bypass = fixture.CreateContext(marketplace))
        {
            var store = f.StoreFor(bypass);
            var another = f.Request with { OperationId = Guid.NewGuid() };
            var key = f.Bind(store, another);
            await using var tx = await bypass.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            var lease = await store.AcquireAsync(key, token);
            Assert.Equal(ReserveReceiptDisposition.Acquired, lease.Disposition);
            var forged = receipt with { OperationId = key.OperationId, EventId = key.ReservedEventId };
            Assert.True(await store.FinalizeAsync(lease.Acquisition!, forged, token));
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => tx.CommitAsync(token));
            Assert.Equal(PostgresErrorCodes.CheckViolation, Postgres(failure)?.SqlState);
        }
        // Even a legally bound second operation cannot take another hold on the same
        // checkout/order intent. A different operation AND claim identity exercises the indexes.
        var second = f.Request with { OperationId = Guid.NewGuid(), ClaimId = Guid.NewGuid() };
        await using (var db = fixture.CreateContext(marketplace))
        {
            var result = await Writer(db).ReserveAsync(f.Scope, f.Proof(second), f.Subject, second, Prepare, Budget(), token);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Conflict, result.ErrorCode);
            Assert.NotNull(result.Receipt);
            Assert.Null(result.Receipt!.Claim);
        }
        await using var check = fixture.CreateContext(marketplace);
        Assert.Equal(1, await check.Set<PromotionClaimRow>().CountAsync(x => x.CheckoutId == f.Request.CheckoutId, token));
        Assert.False(await check.Set<PromotionClaimRow>().AnyAsync(x => x.ClaimId == second.ClaimId, token));
        Assert.False(await check.Set<PromotionClaimAllocationManifestRow>().AnyAsync(x => x.ClaimId == second.ClaimId, token));
        Assert.Equal(1, await check.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == f.Request.OperationId, token));
        Assert.Equal(1, await check.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == second.OperationId, token));
        Assert.Equal(1, await check.OutboxMessages.CountAsync(x => x.Id == receipt.EventId, token));
        Assert.Equal(3, await check.Set<PromotionCapacityMovementRow>().CountAsync(x => x.OperationId == f.Request.OperationId, token));
        Assert.False(await check.Set<PromotionCapacityMovementRow>().AnyAsync(x => x.OperationId == second.OperationId, token));
        var rows = await check.Set<PromotionCapacityRow>().AsNoTracking().Where(x => x.CampaignId == identity.CampaignId).ToArrayAsync(token);
        Assert.Equal(3, rows.Length);
        Assert.All(rows, x =>
        {
            Assert.Equal(8L, x.Version);
            Assert.Equal(x.Kind == (int)CampaignSelectedMovementKind.OrderCount ? 1L : 150_000L, (long)x.Reserved);
        });
    }

    private async Task RecordRejectionAsync(bool marketplace, Scenario f, CancellationToken token)
    {
        await using var db = fixture.CreateContext(marketplace);
        var store = f.StoreFor(db);
        var key = f.Bind(store);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var result = await store.AcquireAsync(key, token);
        Assert.Equal(ReserveReceiptDisposition.Acquired, result.Disposition);
        Assert.True(await store.FinalizeAsync(result.Acquisition!, f.Reject(), token));
        Assert.False(await store.FinalizeAsync(result.Acquisition!, f.Reject(), token));
        await tx.CommitAsync(token);
    }

    private async Task AssertReceiptCountAsync(bool marketplace, Scenario f, int expected, CancellationToken token)
    {
        await using var db = fixture.CreateContext(marketplace);
        Assert.Equal(expected, await db.Set<PromotionOperationReceiptRow>().CountAsync(x => x.OperationId == f.Request.OperationId, token));
        Assert.False(await db.Set<PromotionClaimRow>().AnyAsync(x => x.ClaimId == f.Request.ClaimId, token));
        Assert.False(await db.Set<PromotionCapacityMovementRow>().AnyAsync(x => x.OperationId == f.Request.OperationId, token));
        var key = f.Bind(f.StoreFor(db));
        Assert.False(await db.OutboxMessages.AnyAsync(x => x.Id == key.ReservedEventId, token));
    }

    private async Task WaitForBlockAsync(bool marketplace, int blockedPid, int blockingPid, CancellationToken token, int? alternativeBlocker = null)
    {
        await using var observer = new NpgsqlConnection(fixture.Connection(marketplace));
        await observer.OpenAsync(token);
        await using var cmd = new NpgsqlCommand("SELECT @blocker = ANY(pg_blocking_pids(@blocked)) OR @alternative = ANY(pg_blocking_pids(@blocked))", observer);
        cmd.Parameters.AddWithValue("blocked", blockedPid);
        cmd.Parameters.AddWithValue("blocker", blockingPid);
        cmd.Parameters.AddWithValue("alternative", alternativeBlocker ?? blockingPid);
        for (var i = 0; i < 100; i++)
        {
            if (await cmd.ExecuteScalarAsync(token) is true) return;
            await Task.Delay(50, token);
        }
        Assert.Fail("The second PostgreSQL connection did not wait on the operation receipt lock.");
    }

    private static PostgresException? Postgres(Exception? failure) =>
        failure is null ? null : failure as PostgresException ?? Postgres(failure.InnerException);
}
