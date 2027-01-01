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

internal sealed record PromotionReservePreparedPlan(CampaignCompositionPolicySnapshot Policy, CampaignAcceptedPlanReceipt Receipt);

internal sealed record PromotionReserveWriteResult(PromotionClaimReceipt? Receipt = null, string? ErrorCode = null);

// Internal atomic writer only. It is intentionally NOT registered as IPromotionClaimsV2 or
// as an owner authorization/accepted-plan producer. The future authenticated owner use case
// supplies the real proof and fresh revalidation delegate, never a client-supplied receipt.
internal sealed class PromotionReserveWriter(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, ICurrentAuthenticatedUser user, IClock clock, IIntegrationEventSerializer events)
{
    internal Task<PromotionReserveWriteResult> ReserveAsync(CampaignPolicyScope scope,
        PromotionClaimAuthorization proof, CampaignPlanSubject subject, ReservePromotionClaimRequest request,
        CampaignCompositionPolicySnapshot policy, Func<CancellationToken, Task<CampaignAcceptedPlanReceipt?>> revalidate,
        CampaignRewardWorkBudget budget, CancellationToken token) =>
        ReserveAsync(scope, proof, subject, request, async ct =>
        {
            if (policy is null || revalidate is null || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)) return null;
            var receipt = await revalidate(ct);
            return receipt is null ? null : new PromotionReservePreparedPlan(policy, receipt);
        }, budget, token);

    internal async Task<PromotionReserveWriteResult> ReserveAsync(CampaignPolicyScope scope,
        PromotionClaimAuthorization proof, CampaignPlanSubject subject, ReservePromotionClaimRequest request,
        Func<CancellationToken, Task<PromotionReservePreparedPlan?>> prepare,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null
            || !db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null
            || db.ChangeTracker.Entries().Any() || budget is null)
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
        var receipts = new PromotionReserveReceiptStore(db, commerce, storeCommerce, user, clock);
        var lockStore = new PromotionClaimStore(db, commerce, storeCommerce);
        bool commitStarted = false, ownsTransaction = false;
        PromotionReserveWriteResult? committed = null;
        try
        {
            var key = receipts.Bind(scope, proof, subject, request, budget, token);
            if (key is null) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
            // An authentic replay returns the original result without the time-sensitive
            // revalidation delegate, price/budget calculation or lock/write transaction.
            var before = key.ReplayOnly ? await receipts.LookupPrimaryAsync(key, token) : await receipts.LookupAsync(key, token);
            if (before.Disposition != ReserveReceiptDisposition.Missing) return Replay(key, before);
            // A missing receipt on an expired/advanced Order intent proves neither success nor permission to create a hold.
            if (key.ReplayOnly) return new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);
            if (prepare is null)
                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);

            // All external owner work is before the transaction. No callbacks, owner RPC,
            // reprice, cache refresh or large award serialization after locking.
            var fresh = await prepare(token);
            if (fresh is null || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(fresh.Policy.Rules))
                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
            var (policy, plan) = fresh;
            if (plan is not { Revalidated: true, ClaimEvidence: not null }
                || plan.Header.Scope != scope || plan.Header.Subject != subject
                || plan.Header.CartId != key.CartId || plan.Header.CartVersion != key.CartVersion
                || plan.Header.CheckoutId != key.CheckoutId || plan.Header.OrderIntentId != key.OrderIntentId
                || plan.Header.Policy != policy.Identity || plan.Header.Policy.Version != key.PolicyVersion
                || plan.Header.Policy.Fingerprint != key.PolicyFingerprint || plan.Hashes.PlanId != key.PlanId
                || plan.Header.Generation != key.Generation || plan.Header.Currency != key.Currency || plan.Header.CurrencyScale != key.CurrencyScale
                || plan.Header.AcceptedFrom != key.AcceptedFrom || plan.Header.AcceptedUntil != key.AcceptedUntil
                || plan.Hashes.PlanFingerprint != key.AcceptedFingerprint
                || plan.Winner.CandidateIds is not { Count: 1 }
                || plan.Coupon?.Reference != key.ProtectedCouponReference)
                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Stale);
            var allocations = PromotionClaimAllocationProjection.Project(key.ClaimId, plan, budget, token);
            if (allocations is not { Count: > 0 }) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
            var preparedRows = PromotionClaimAllocationIntegrity.PrepareRows(allocations, budget, token);
            if (preparedRows is null) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
            var eventId = key.ReservedEventId;
            if (System.Transactions.Transaction.Current is not null
                || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any())
                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);

            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            ownsTransaction = true;
            var acquired = await receipts.AcquireAsync(key, token);
            if (acquired.Disposition != ReserveReceiptDisposition.Acquired || acquired.Acquisition is not { } lease)
                return Replay(key, acquired); // nothing acquired; disposal rolls back an empty transaction
            // Includes owner-proven bucket initialization as well as all winner effects.
            await tx.CreateSavepointAsync("reserve_effects", token);
            var fenceStart = System.Diagnostics.Stopwatch.GetTimestamp();
            PromotionClaimStore.ReserveFence? fence;
            try { fence = await lockStore.LockReserveAsync(lease, plan, policy, budget, token); }
            finally { PromotionClaimTelemetry.Fence("reserve", fenceStart); }
            if (fence is null) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
            var state = fence.Domain.State;
            var changes = fence.Domain.Changes;
            PromotionClaimReceipt final;
            if (fence.Domain.Outcome != CampaignClaimDomainOutcome.Prepared)
            {
                var error = fence.Domain.Outcome switch
                {
                    CampaignClaimDomainOutcome.RepriceRequired => PromotionErrorCodes.CheckoutV2Stale,
                    CampaignClaimDomainOutcome.CapacityExceeded => PromotionErrorCodes.CheckoutV2Capacity,
                    CampaignClaimDomainOutcome.Conflict => PromotionErrorCodes.CheckoutV2Conflict,
                    _ => null
                };
                if (error is null) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                await tx.RollbackToSavepointAsync("reserve_effects", token);
                db.ChangeTracker.Clear();
                final = Rejected(key, error);
            }
            else
            {
                if (state is null || changes is not { Count: > 0 }) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                try
                {
                    var staged = Stage(key, plan, fence, state, changes, allocations, eventId, budget, token);
                    if (staged is null) return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                    // All positive winner movements in one conditional update; locked nonwinners
                    // never move. Every row must match its expected version and still fit the cap.
                    var keys = changes.Select(x => x.Before.BucketKey).ToArray();
                    var versions = changes.Select(x => x.Before.Version).ToArray();
                    var deltas = changes.Select(x => x.ReservedDelta).ToArray();
                    var campaign = plan.Winner.CandidateIds[0].CampaignId;
                    var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE promotion.promotion_capacity p
                        SET reserved = p.reserved + x.delta, version = p.version + 1
                        FROM unnest(CAST({keys} AS text[]), CAST({versions} AS bigint[]), CAST({deltas} AS bigint[]))
                            AS x(bucket_key, expected_version, delta)
                        WHERE p.campaign_id = {campaign} AND p.bucket_key = x.bucket_key
                            AND p.version = x.expected_version AND x.delta > 0
                            AND (p.limit_mode = 'unlimited' OR (p.limit_mode = 'limited'
                                 AND p.reserved + p.consumed + x.delta <= p.effective_limit_units))
                        """, token);
                    if (count != changes.Count)
                    {
                        await tx.RollbackToSavepointAsync("reserve_effects", token);
                        db.ChangeTracker.Clear();
                        final = Rejected(key, PromotionErrorCodes.CheckoutV2Stale);
                    }
                    else
                    {
                        int couponRows = 0;
                        if (fence.Coupon is { } coupon)
                        {
                            if (fence.CouponDelta is not { } delta
                                || !await new PromotionCouponClaimLedger(db).StageReserveAsync(coupon, delta,
                                    key.ClaimId, key.OperationId, fence.DatabaseNow, token))
                                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                            couponRows = 2;
                        }
                        else if (plan.Coupon is not null || fence.CouponDelta is not null)
                            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                        // EF orders member, allocation parent/share, demand and movement FKs.
                        // One SaveChanges (provider-batched); no per-line/benefit write roundtrip.
                        if (await db.SaveChangesAsync(token) != staged.RowCount + couponRows)
                            throw new DbUpdateConcurrencyException(PromotionErrorCodes.CheckoutV2Unavailable);
                        final = new(key.OperationId, key.ClaimId,
                            new(key.ClaimId, key.CheckoutId, PromotionClaimStatus.Reserved, 1, state.ExpiresAt), eventId);
                        if (!await new PromotionClaimAllocationManifestStore(db, receipts).StageReserveAsync(
                            lease, staged.Claim, staged.Campaign, final, allocations, preparedRows, budget, token))
                            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
                    }
                }
                catch (Exception ex) when (IsClaimIdentityConflict(ex))
                {
                    // A different operation for an absent checkout can win at the unique
                    // index after our initial read. Roll back ALL effects, not just inserts.
                    await tx.RollbackToSavepointAsync("reserve_effects", token);
                    db.ChangeTracker.Clear();
                    final = Rejected(key, PromotionErrorCodes.CheckoutV2Conflict);
                }
            }

            if (!await receipts.FinalizeAsync(lease, final, token))
                return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable); // disposal rolls back all effects
            token.ThrowIfCancellationRequested();
            commitStarted = true;
            // After sending commit, cancellation cannot convert a durable success into failure.
            await tx.CommitAsync(CancellationToken.None);
            committed = new(final, final.RejectionCode);
            return committed;
        }
        catch (Exception) when (commitStarted)
        {
            // If commit returned successfully but disposal failed, the exact result is known.
            // Otherwise the authenticated executor may perform a primary-only receipt read
            // on a fresh context. Never mint another operation ID or re-execute unknown commit.
            return committed ?? new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);
        }
        catch (Exception ex) when (ownsTransaction && Postgres(ex) is { SqlState: PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.LockNotAvailable })
        {
            // The internal authenticated executor retries only a known aborted transaction,
            // with fresh context/proof, the same operation/key and bounded backoff.
            PromotionClaimTelemetry.Technical("reserve", Postgres(ex)?.SqlState == PostgresErrorCodes.LockNotAvailable ? "lock_timeout" : "serialization_or_deadlock");
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Retryable);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            PromotionClaimTelemetry.Technical("reserve", "resource_limit");
            token.ThrowIfCancellationRequested();
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException)
        {
            // No SQL diagnostics or uncertain success are returned as product outcomes.
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
        }
        finally
        {
            if (ownsTransaction) db.ChangeTracker.Clear();
        }
    }

    private sealed record StagedReserve(int RowCount, PromotionClaimRow Claim, PromotionClaimCampaignRow Campaign);

    private StagedReserve? Stage(PromotionReserveReceiptStore.Key key, CampaignAcceptedPlanReceipt plan,
        PromotionClaimStore.ReserveFence fence, CampaignClaimDomainState state,
        IReadOnlyList<CampaignClaimBucketChange> changes, IReadOnlyList<PromotionClaimAllocationRow> allocations,
        Guid eventId, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var h = plan.Header;
        var candidate = plan.Winner.CandidateIds[0];
        var pub = fence.Publications.SingleOrDefault(x => x.CampaignId == candidate.CampaignId && x.RevisionId == candidate.RevisionId);
        if (pub is null || state.ClaimId != key.ClaimId || state.Header != h || state.Hashes != plan.Hashes
            || state.Status != PromotionClaimStatus.Reserved || state.Version != 1 || state.CreatedAt != fence.DatabaseNow
            || state.ExpiresAt != h.AcceptedUntil || changes.Count != state.Demands.Count
            || allocations.Any(x => x.ClaimId != key.ClaimId || x.CampaignId != candidate.CampaignId))
            return null;
        budget.ChargeWork((long)fence.LockedRows.Count + state.Demands.Count + changes.Count + allocations.Count);
        var locked = fence.LockedRows.ToDictionary(x => x.BucketKey, StringComparer.Ordinal);
        var demand = state.Demands.ToDictionary(x => x.BucketKey, StringComparer.Ordinal);
        var demands = new List<PromotionClaimDemandRow>(changes.Count);
        var movements = new List<PromotionCapacityMovementRow>(changes.Count);
        foreach (var change in changes)
        {
            token.ThrowIfCancellationRequested();
            var before = change.Before;
            if (change.ReservedDelta <= 0 || change.ConsumedDelta != 0
                || before.Identity.CampaignId != candidate.CampaignId
                || !locked.TryGetValue(before.BucketKey, out var row) || row.DefinitionVersion != pub.DefinitionVersion
                || row.Version != before.Version || row.Reserved != before.Reserved || row.Consumed != before.Consumed
                || !demand.Remove(before.BucketKey, out var d) || d.Units != change.ReservedDelta
                || d.Identity != before.Identity || d.Scale != before.Scale
                || change.After.Version != before.Version + 1 || change.After.Reserved != before.Reserved + d.Units
                || change.After.Consumed != before.Consumed)
                return null;
            demands.Add(new()
            {
                ClaimId = key.ClaimId, CampaignId = candidate.CampaignId, BucketKey = before.BucketKey,
                Scale = d.Scale, Units = d.Units, DefinitionVersion = row.DefinitionVersion
            });
            movements.Add(new()
            {
                ClaimId = key.ClaimId, CampaignId = candidate.CampaignId, BucketKey = before.BucketKey,
                TransitionVersion = 1, OperationId = key.OperationId, Kind = "reserve",
                ReservedDelta = d.Units, ConsumedDelta = 0, OccurredAt = state.CreatedAt
            });
        }
        if (demand.Count != 0) return null;
        var claim = new PromotionClaimRow
        {
            ClaimId = key.ClaimId, ScopeFingerprint = key.Namespace, ActorUserId = h.Subject.ActorUserId,
            CustomerId = h.Subject.CustomerId, GuestBinding = h.Subject.GuestBinding, CartId = h.CartId,
            CartVersion = h.CartVersion, CheckoutId = h.CheckoutId, OrderIntentId = h.OrderIntentId,
            PlanId = plan.Hashes.PlanId, AcceptedFingerprint = plan.Hashes.PlanFingerprint, PolicyVersion = h.Policy.Version,
            PolicyFingerprint = h.Policy.Fingerprint, Generation = h.Generation, Currency = h.Currency,
            CurrencyScale = h.CurrencyScale, Status = "reserved", Version = 1, AcceptedFrom = h.AcceptedFrom,
            CreatedAt = state.CreatedAt, ExpiresAt = state.ExpiresAt
        };
        var member = new PromotionClaimCampaignRow
        {
            ClaimId = key.ClaimId, CampaignId = candidate.CampaignId, RevisionId = candidate.RevisionId,
            CommercialRevision = pub.CommercialRevision, PublicationVersion = pub.PublicationVersion, Epoch = pub.Epoch,
            TermsFingerprint = pub.TermsFingerprint, PayloadHash = pub.PayloadHash, PolicyVersion = h.Policy.Version,
            PolicyFingerprint = h.Policy.Fingerprint, EvidenceHash = pub.EvidenceHash,
            WindowFrom = h.AcceptedFrom, WindowUntil = h.AcceptedUntil
        };
        db.Add(claim);
        db.Add(member);
        db.AddRange(allocations);
        db.AddRange(demands);
        db.AddRange(movements);
        var metadata = new EventMetadata(eventId, state.CreatedAt, PromotionClaimReservedIntegrationEvent.EventTypeName,
            null, 1, h.Scope.TenantId, h.Scope.DeploymentId, h.Scope.Edition);
        var evt = new PromotionClaimReservedIntegrationEvent
        {
            Metadata = metadata, ScopeFingerprint = key.Namespace, ClaimId = key.ClaimId, CheckoutId = key.CheckoutId, CampaignId = candidate.CampaignId,
            ClaimVersion = state.Version, ExpiresAt = state.ExpiresAt
        };
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = eventId, OccurredAt = NodaTime.Instant.FromDateTimeOffset(state.CreatedAt), EventType = metadata.EventType,
            Payload = events.SerializePayload(evt), Version = 1, TenantId = h.Scope.TenantId,
            DeploymentId = h.Scope.DeploymentId, Edition = h.Scope.Edition.ToString()
        });
        return new(checked(3 + allocations.Count + demands.Count + movements.Count), claim, member);
    }

    private static PromotionClaimReceipt Rejected(PromotionReserveReceiptStore.Key key, string code) =>
        new(key.OperationId, key.ClaimId, null, null, code);
    private static PromotionReserveWriteResult Replay(PromotionReserveReceiptStore.Key key,
        PromotionReserveReceiptStore.ReceiptResult result)
    {
        if (result.Disposition == ReserveReceiptDisposition.Conflict)
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Conflict);
        if (result.Disposition == ReserveReceiptDisposition.Replay && result.Stored is { } row
            && PromotionReserveReceiptStore.Decode(key, row) is { } receipt)
            return new(receipt, receipt.RejectionCode);
        return new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
    }

    private static PostgresException? Postgres(Exception ex) =>
        ex as PostgresException ?? ex.InnerException as PostgresException;
    private static bool IsClaimIdentityConflict(Exception ex) =>
        Postgres(ex) is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName:
            "pk_promotion_claims" or "ux_pclaim_checkout" or "ux_pclaim_intent" };
}
