using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Storefront;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Messaging;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.Promotion.Tests.Behavior;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task V10_reconciliation_catches_real_drift_stops_only_new_admission_and_preserves_terminal_obligations(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        var f = await V10ReserveAsync(marketplace, 300, token);
        var otherId = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seed = new Scenario(marketplace, 1, f, otherId, true);
        long generation;
        await using (var db = TerminalFixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, token);
        var next = new Scenario(marketplace, generation, f, otherId, true);
        var worker = new User(null);
        var options = V10Options(marketplace);
        var resolver = V10Resolver(marketplace, f);
        var reader = new PromotionReconciliationReader(options, resolver, f.CommerceAccessor, f.StoreAccessor, worker);
        var stop = new PromotionReconciliationStopStore(options, resolver, f.CommerceAccessor, f.StoreAccessor, worker,
            NullLogger<PromotionReconciliationStopStore>.Instance);
        static CampaignRewardWorkBudget AuditBudget() => new(new(100_000, 32L * 1024 * 1024));
        async Task<PromotionReconciliationEvidence?> AuditAsync()
        {
            PromotionReconciliationCursor? cursor = null;
            PromotionReconciliationEvidence? fault = null;
            bool couponLaneSeen = false;
            for (var i = 0; i < 12; ++i)
            {
                var page = Assert.IsType<PromotionReconciliationPage>(await reader.ReadAsync(f.Scope, cursor, 100, AuditBudget(), token));
                fault ??= page.Evidence;
                couponLaneSeen |= page.Lane == PromotionReconciliationLane.Coupons;
                cursor = page.Next;
                if (cursor is null)
                {
                    Assert.True(couponLaneSeen);
                    return fault;
                }
            }
            throw new InvalidOperationException("TEST-ONLY: bounded audit did not finish its small fixture.");
        }
        Assert.Null(await AuditAsync());
        var campaign = f.Prepared!.Receipt.Winner.CandidateIds[0].CampaignId;
        // Real counter UPDATE passes the storage monotonic-version check but has no corresponding
        // journal delta. This deliberately simulates corruption in an isolated test database.
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_capacity SET reserved=reserved+1,version=version+1
                WHERE campaign_id={campaign} AND bucket_key=(SELECT bucket_key FROM promotion.promotion_capacity
                    WHERE campaign_id={campaign} ORDER BY bucket_key LIMIT 1)
                """, token);
            Assert.Equal(1, changed);
        }
        var evidence = Assert.IsType<PromotionReconciliationEvidence>(await AuditAsync());
        Assert.True(evidence.Faults.HasFlag(PromotionReconciliationFault.Balance));
        Assert.True(await stop.StopAsync(evidence, AuditBudget(), token));
        Assert.True(await stop.StopAsync(evidence, AuditBudget(), token)); // idempotent, no reopen
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(f.Scope, Budget(), token);
        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            Assert.True(await PromotionReconciliationStopStore.IsStoppedAsync(db, ns, token));
            Assert.Equal(1, await db.Set<PromotionReconciliationStopRow>().CountAsync(x => x.ScopeFingerprint == ns, token));
            var writer = new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor, next.Actor, new FixedClock(next.Now), serializer);
            // Second campaign is unused, same verified namespace and current generation. Only the latch blocks it.
            var denied = await writer.ReserveAsync(next.Scope, next.Proof(next.Request, principalOverride: OrderPromotionClaimAuthorizer.Principal),
                next.Subject, next.Request, _ => Task.FromResult<PromotionReservePreparedPlan?>(next.Prepared), Budget(), token);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Stale, denied.ErrorCode);
            Assert.Null(denied.Receipt?.Claim);
            Assert.Equal(0, await db.Set<PromotionClaimRow>().CountAsync(x => x.ClaimId == next.Request.ClaimId, token));
            Assert.All(await db.Set<PromotionCapacityRow>().Where(x => x.CampaignId == otherId.CampaignId).ToArrayAsync(token),
                x => Assert.Equal(0L, (long)x.Reserved));
            // Latch is not an excuse to erase an already-finalized reserve receipt.
            var replay = await new PromotionReserveWriter(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(f.Now), serializer)
                .ReserveAsync(f.Scope, f.Proof(f.Request, true, principalOverride: OrderPromotionClaimAuthorizer.Principal),
                    f.Subject, f.Request, _ => throw new InvalidOperationException("Reserve receipt replay must not recalculate."), Budget(), token);
            Assert.Equal(PromotionClaimStatus.Reserved, replay.Receipt!.Claim!.Status);
        }
        var release = new PromotionTerminalCommand(PromotionClaimOperation.Release, Guid.NewGuid(), f.Request.ClaimId,
            f.Request.CheckoutId, f.Request.OrderIntentId, 1, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        var terminal = await V10Executor(marketplace, f, release, f.Now, false, false).Executor.ExecuteAsync(release, Budget(), token);
        Assert.Null(terminal.ErrorCode);
        Assert.Equal(PromotionClaimStatus.Released, terminal.Receipt!.Claim!.Status);
        Assert.NotNull(await AuditAsync()); // neither release nor reconciliation silently repairs the injected drift
        // A separately provisioned namespace still admits a valid fresh singleton.
        var unrelated = await V10ReserveAsync(marketplace, 300, token);
        Assert.NotEqual(f.Scope, unrelated.Scope);
        await using var final = TerminalFixture.CreateContext(marketplace);
        Assert.False(await PromotionReconciliationStopStore.IsStoppedAsync(final,
            CampaignEconomicPublicationPolicy.ScopeHash(unrelated.Scope, Budget(), token), token));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task V10_outbox_rejects_duplicate_or_orphan_business_evidence_but_allows_dispatch_progress(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = deadline.Token;
        var f = await V10ReserveAsync(marketplace, 300, token);
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(f.Scope, Budget(), token);
        var eventId = PromotionClaimEventIdentity.Reserved(ns, f.Request.ClaimId, f.Request.OperationId, Budget(), token);
        await using var db = TerminalFixture.CreateContext(marketplace);
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.outbox_messages SET processed_at=clock_timestamp() WHERE id={eventId}
            """, token));
        var changed = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.outbox_messages SET payload=payload||' ' WHERE id={eventId}
            """, token));
        Assert.Equal(PostgresErrorCodes.CheckViolation, changed.SqlState);
        var dupeId = Guid.NewGuid();
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.outbox_messages(id,occurred_at,event_type,payload,version,tenant_id,deployment_id,edition,attempt_count)
            SELECT {dupeId},occurred_at,event_type,payload,version,tenant_id,deployment_id,edition,0
            FROM promotion.outbox_messages WHERE id={eventId}
            """, token));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        var orphanId = Guid.NewGuid(); var unknownClaim = Guid.NewGuid();
        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
        {
            // Deferred guard validates against final committed claim evidence (including scope).
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.outbox_messages(id,occurred_at,event_type,payload,version,tenant_id,deployment_id,edition,attempt_count)
                SELECT {orphanId},occurred_at,event_type,jsonb_set(payload::jsonb,ARRAY['claimId'],to_jsonb(CAST({unknownClaim} AS text)))::text,
                    version,tenant_id,deployment_id,edition,0 FROM promotion.outbox_messages WHERE id={eventId}
                """, token);
            var bad = await Assert.ThrowsAnyAsync<Exception>(() => tx.CommitAsync(token));
            Assert.Equal(PostgresErrorCodes.CheckViolation, Postgres(bad)?.SqlState);
        }
        Assert.Equal(1, await db.OutboxMessages.CountAsync(x => x.Id == eventId, token));
        Assert.Equal(0, await db.OutboxMessages.CountAsync(x => x.Id == dupeId || x.Id == orphanId, token));
    }
}
