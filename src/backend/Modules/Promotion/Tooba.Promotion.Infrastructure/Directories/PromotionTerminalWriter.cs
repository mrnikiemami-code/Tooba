using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Events;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record PromotionTerminalWriteResult(PromotionClaimReceipt? Receipt = null, string? ErrorCode = null);

/// <summary>Atomic local terminal writer; only for independently verified terminal owner
/// capabilities. Not a public endpoint, DI registration, expiry-barrier producer or reaper.</summary>
internal sealed class PromotionTerminalWriter(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, ICurrentAuthenticatedUser user, IClock clock, IIntegrationEventSerializer events)
{
    internal async Task<PromotionTerminalWriteResult> ExecuteAsync(CampaignPolicyScope scope, PromotionClaimAuthorization proof,
        CampaignPlanSubject subject, PromotionTerminalCommand command, CampaignRewardWorkBudget budget, bool skipLocked,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || !db.Database.IsNpgsql()
            || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any() || budget is null)
            return Unavailable();
        var receipts = new PromotionTerminalReceiptStore(db, commerce, storeCommerce, user, clock);
        bool commitStarted = false, ownsTransaction = false;
        PromotionTerminalWriteResult? committed = null;
        try
        {
            var key = receipts.Bind(scope, proof, subject, command, budget, token);
            if (key is null || skipLocked && command.Operation != PromotionClaimOperation.Expire) return Unavailable();
            // Exact durable replay precedes any state, lock or expiry decision.
            var prior = await receipts.LookupPrimaryAsync(key, token);
            if (prior.Disposition != TerminalReceiptDisposition.Missing) return Replay(key, prior);
            if (key.ReplayOnly) return new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);

            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            ownsTransaction = true;
            // A sweep never waits indefinitely on a competing receipt, campaign or bucket.
            // PostgreSQL lock timeout abort is retryable for an interactive command, deferred for a sweep.
            if (skipLocked) await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '250ms'", token);
            var acquired = await receipts.AcquireAsync(key, token);
            if (acquired.Disposition != TerminalReceiptDisposition.Acquired || acquired.Acquisition is not { } lease)
                return Replay(key, acquired);
            await tx.CreateSavepointAsync("terminal_effects", token);
            var fenceStart = System.Diagnostics.Stopwatch.GetTimestamp();
            PromotionTerminalClaimStore.TerminalFence? fence;
            try { fence = await new PromotionTerminalClaimStore(db, commerce, storeCommerce).LockTerminalAsync(lease, budget, skipLocked, token); }
            finally { PromotionClaimTelemetry.Fence("terminal", fenceStart); }
            if (fence is null || !receipts.Current(key)) return Unavailable();
            PromotionClaimReceipt final;
            if (fence.Domain.Outcome == CampaignClaimDomainOutcome.Conflict)
            {
                await tx.RollbackToSavepointAsync("terminal_effects", token);
                final = Conflict(key);
            }
            else if (fence.Domain.Outcome is CampaignClaimDomainOutcome.Prepared or CampaignClaimDomainOutcome.ExpiredInsteadOfCommit)
            {
                try
                {
                    var staged = await StageAsync(key, fence, budget, token);
                    if (staged is null) return Unavailable(); // disposal rolls back every effect and pending receipt
                    final = staged;
                }
                catch (Exception ex) when (IsOrderIdentityConflict(ex))
                {
                    await tx.RollbackToSavepointAsync("terminal_effects", token);
                    db.ChangeTracker.Clear();
                    final = Conflict(key);
                }
            }
            else return Unavailable(); // data inconsistency, budget, or missing proof is not a business conflict

            if (!await receipts.FinalizeAsync(lease, final, token)) return Unavailable();
            token.ThrowIfCancellationRequested();
            commitStarted = true;
            await tx.CommitAsync(CancellationToken.None);
            committed = new(final, final.RejectionCode);
            return committed;
        }
        catch (Exception ex) when (commitStarted && committed is null && Postgres(ex) is
            { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.LockNotAvailable })
        {
            PromotionClaimTelemetry.Technical("terminal", "known_commit_abort");
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Retryable);
        }
        catch (Exception) when (commitStarted)
        {
            // Never re-execute an ambiguous COMMIT in the same invocation.
            return committed ?? new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);
        }
        catch (Exception ex) when (ownsTransaction && Postgres(ex) is { SqlState: PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.LockNotAvailable })
        {
            PromotionClaimTelemetry.Technical("terminal", Postgres(ex)?.SqlState == PostgresErrorCodes.LockNotAvailable ? "lock_timeout" : "serialization_or_deadlock");
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Retryable);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            PromotionClaimTelemetry.Technical("terminal", "resource_limit");
            token.ThrowIfCancellationRequested();
            return Unavailable();
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException)
        {
            return Unavailable();
        }
        finally { if (ownsTransaction) db.ChangeTracker.Clear(); }
    }

    private async Task<PromotionClaimReceipt?> StageAsync(PromotionTerminalReceiptStore.Key key,
        PromotionTerminalClaimStore.TerminalFence fence, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var state = fence.Domain.State; var changes = fence.Domain.Changes;
        var claim = fence.Claim; var member = fence.Member; var cmd = key.Command;
        if (state is null || claim is null || member is null || changes is not { Count: > 0 }
            || changes.Count != fence.LockedRows.Count || changes.Count != state.Demands.Count
            || state.ClaimId != cmd.ClaimId || claim.ClaimId != state.ClaimId || member.ClaimId != state.ClaimId
            || state.Header.Scope != key.Scope || state.Header.Subject != key.Subject || state.Header.CartId != key.CartId
            || state.Version != 2 || claim.Version != cmd.ExpectedVersion || state.TerminalAt != fence.DatabaseNow
            || state.ExpiresAt != claim.ExpiresAt || state.Header.CheckoutId != cmd.CheckoutId || state.Header.OrderIntentId != cmd.OrderIntentId
            || state.Status is not (PromotionClaimStatus.Consumed or PromotionClaimStatus.Released or PromotionClaimStatus.Expired))
            return null;
        var lateCommit = fence.Domain.Outcome == CampaignClaimDomainOutcome.ExpiredInsteadOfCommit;
        if (lateCommit && (cmd.Operation != PromotionClaimOperation.Commit || state.Status != PromotionClaimStatus.Expired || key.ExpiryBarrierReference is null)
            || !lateCommit && state.Status != cmd.Destination) return null;
        var consume = state.Status == PromotionClaimStatus.Consumed;
        if (consume ? state.ConsumedOrderId != cmd.OrderId || !state.ConsumedOrderId.HasValue : state.ConsumedOrderId.HasValue) return null;
        var status = state.Status switch { PromotionClaimStatus.Consumed => "consumed", PromotionClaimStatus.Released => "released", _ => "expired" };
        var movementKind = state.Status switch { PromotionClaimStatus.Consumed => "consume", PromotionClaimStatus.Released => "release", _ => "expire" };
        var reason = state.Status switch
        {
            PromotionClaimStatus.Consumed => null,
            PromotionClaimStatus.Expired => lateCommit ? "late_commit_expired" : "expiry_barrier",
            _ => cmd.ReleaseReason switch
            {
                PromotionClaimReleaseReason.CheckoutCancelled => "checkout_cancelled",
                PromotionClaimReleaseReason.OrderRejected => "order_rejected",
                PromotionClaimReleaseReason.Compensation => "compensation",
                _ => null
            }
        };
        if (!consume && reason is null) return null;
        budget.ChargeWork(4L * changes.Count);
        budget.ChargePayload(128L * changes.Count);
        var locked = fence.LockedRows.ToDictionary(x => x.BucketKey, StringComparer.Ordinal);
        var frozen = state.Demands.ToDictionary(x => x.BucketKey, StringComparer.Ordinal);
        var journal = new List<PromotionCapacityMovementRow>(changes.Count);
        foreach (var change in changes)
        {
            token.ThrowIfCancellationRequested();
            var before = change.Before;
            if (!locked.Remove(before.BucketKey, out var row) || !frozen.Remove(before.BucketKey, out var demand)
                || row.CampaignId != member.CampaignId || before.Identity.CampaignId != member.CampaignId
                || demand.Identity != before.Identity || demand.Scale != before.Scale || demand.Units <= 0
                || row.Scale != before.Scale || row.Version != before.Version || row.Reserved != before.Reserved || row.Consumed != before.Consumed
                || change.ReservedDelta != -demand.Units || change.ConsumedDelta != (consume ? demand.Units : 0)
                || change.After.Version != before.Version + 1 || change.After.Reserved != before.Reserved + change.ReservedDelta
                || change.After.Consumed != before.Consumed + change.ConsumedDelta)
                return null;
            journal.Add(new()
            {
                ClaimId = state.ClaimId, CampaignId = member.CampaignId, BucketKey = before.BucketKey, TransitionVersion = 2,
                OperationId = cmd.OperationId, Kind = movementKind, ReservedDelta = change.ReservedDelta,
                ConsumedDelta = change.ConsumedDelta, OccurredAt = fence.DatabaseNow, Reason = reason
            });
        }
        if (locked.Count != 0 || frozen.Count != 0) return null;
        // One set update using original frozen positive units and exact versions. Terminal
        // never checks today's cap against an already reserved obligation or resets a bucket.
        var keys = changes.Select(x => x.Before.BucketKey).ToArray();
        var versions = changes.Select(x => x.Before.Version).ToArray();
        var reserved = changes.Select(x => x.ReservedDelta).ToArray();
        var consumed = changes.Select(x => x.ConsumedDelta).ToArray();
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_capacity p
            SET reserved=p.reserved+x.dr, consumed=p.consumed+x.dc, version=p.version+1
            FROM unnest(CAST({keys} AS text[]), CAST({versions} AS bigint[]), CAST({reserved} AS bigint[]), CAST({consumed} AS bigint[]))
                AS x(bucket_key,expected_version,dr,dc)
            WHERE p.campaign_id={member.CampaignId} AND p.bucket_key=x.bucket_key AND p.version=x.expected_version
                AND x.dr < 0 AND p.reserved >= -x.dr AND (x.dc=0 OR x.dc=-x.dr)
            """, token);
        if (count != changes.Count) return null;
        count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_claims SET status={status},version=2,consumed_order_id={state.ConsumedOrderId},
                terminal_at={fence.DatabaseNow},terminal_reason={reason}
            WHERE claim_id={state.ClaimId} AND scope_fingerprint={key.Namespace} AND status='reserved' AND version={cmd.ExpectedVersion}
            """, token);
        if (count != 1) return null;
        if (consume)
        {
            count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_claim_campaigns SET order_id={state.ConsumedOrderId}
                WHERE claim_id={state.ClaimId} AND campaign_id={member.CampaignId} AND revision_id={member.RevisionId} AND order_id IS NULL
                """, token);
            if (count != 1) return null;
        }
        int couponRows = 0;
        if (fence.Coupon is { } held)
        {
            if (!await new PromotionCouponClaimLedger(db).StageTerminalAsync(held, key.Scope, state.Status,
                    cmd.OperationId, fence.DatabaseNow, token)) return null;
            couponRows = 1;
        }
        // Only journal and event are inserted; original award/share/definition/demand stay immutable.
        var eventId = state.Status == PromotionClaimStatus.Expired ? key.ExpiredEventId : key.EventId;
        var h = state.Header;
        var metadata = new EventMetadata(eventId, fence.DatabaseNow, PromotionClaimTerminalIntegrationEvent.EventTypeName,
            null, 1, h.Scope.TenantId, h.Scope.DeploymentId, h.Scope.Edition);
        var evt = new PromotionClaimTerminalIntegrationEvent
        {
            Metadata = metadata, ScopeFingerprint = key.Namespace, ClaimId = state.ClaimId, CheckoutId = cmd.CheckoutId, CampaignId = member.CampaignId,
            ClaimVersion = 2, TerminalState = status, OrderId = state.ConsumedOrderId, ExpiresAt = state.ExpiresAt
        };
        db.AddRange(journal);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = eventId, OccurredAt = NodaTime.Instant.FromDateTimeOffset(fence.DatabaseNow),
            EventType = metadata.EventType, Payload = events.SerializePayload(evt), Version = 1,
            TenantId = h.Scope.TenantId, DeploymentId = h.Scope.DeploymentId, Edition = h.Scope.Edition.ToString()
        });
        if (await db.SaveChangesAsync(token) != journal.Count + 1 + couponRows)
            throw new DbUpdateConcurrencyException(PromotionErrorCodes.CheckoutV2Unavailable);
        return new(cmd.OperationId, state.ClaimId, new(state.ClaimId, cmd.CheckoutId, state.Status, 2, state.ExpiresAt),
            eventId, lateCommit ? PromotionErrorCodes.CheckoutV2Stale : null);
    }

    private static PromotionTerminalWriteResult Unavailable() => new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
    private static PromotionClaimReceipt Conflict(PromotionTerminalReceiptStore.Key key) =>
        new(key.Command.OperationId, key.Command.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Conflict);
    private static PromotionTerminalWriteResult Replay(PromotionTerminalReceiptStore.Key key, PromotionTerminalReceiptStore.ReceiptResult result)
    {
        if (result.Disposition == TerminalReceiptDisposition.Conflict) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Conflict);
        if (result.Disposition == TerminalReceiptDisposition.Replay && result.Stored is { } row
            && PromotionTerminalReceiptStore.Decode(key, row) is { } receipt) return new(receipt, receipt.RejectionCode);
        return Unavailable();
    }
    private static PostgresException? Postgres(Exception ex) => ex as PostgresException ?? ex.InnerException as PostgresException;
    private static bool IsOrderIdentityConflict(Exception ex) => Postgres(ex) is
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_pclaim_order" or "ux_pcc_order" };
}
