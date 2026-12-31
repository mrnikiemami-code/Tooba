using System.Numerics;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure exact capacity/state transitions. Only immutable positive demands move balances.
/// A returned change set is atomic intent, not a write. Persistence, event proofs, idempotent receipt,
/// uniqueness, deterministic locking and current DB time are still required by the application handler.</summary>
public static class CampaignClaimLifecycle
{
    private static readonly BigInteger Maximum = BigInteger.Pow(10, 38) - 1;

    /// <summary>Validate the observed bucket and calculate its available capacity.</summary>
    public static bool TryAvailable(CampaignClaimBucketBalance b, out long? available)
    {
        available = null;
        if (b is null || !CampaignCapacityBucketKey.Matches(b.Identity, b.BucketKey, b.Scale)
            || b.Identity is null || b.Version <= 0 || b.Reserved < 0 || b.Reserved > Maximum
            || b.Consumed < 0 || b.Consumed > Maximum) return false;
        if (b.LimitMode == "unlimited") return b.EffectiveLimitUnits is null;
        if (b.LimitMode != "limited" || b.EffectiveLimitUnits is not long limit || limit < 0) return false;
        // No saturation of stored balances when cap is lowered. Only new available capacity is clamped.
        available = (long)BigInteger.Max(BigInteger.Zero, limit - b.Reserved - b.Consumed);
        return true;
    }

    // Each outstanding hold has one future terminal version and may be fully consumed.
    // Positive integral demands and version-1 initialization bound the number of existing
    // holds by both reserved units and prior versions. Never create an unfinishable hold.
    internal static bool HasTerminalHeadroom(CampaignClaimBucketBalance b, long demand) =>
        demand > 0 && b.Version > 0 && b.Reserved >= 0 && b.Consumed >= 0
        && b.Reserved + b.Consumed + demand <= Maximum
        && (BigInteger)b.Version + 2 + BigInteger.Min(b.Reserved, b.Version - 1) <= long.MaxValue;

    /// <summary>Calculate the atomic reserve result for a Domain-issued revalidated plan.</summary>
    public static CampaignClaimDomainResult Reserve(Guid claimId, CampaignAcceptedPlanReceipt receipt,
        CampaignAcceptedLocalVersions lockedVersions, IReadOnlyList<CampaignClaimBucketBalance> lockedBalances,
        DateTimeOffset now, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (claimId == Guid.Empty || receipt is not { Revalidated: true } || !receipt.Winner.HasGrant || now.UtcTicks % 10 != 0
                || !CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, lockedVersions, now, budget, token))
                return new(CampaignClaimDomainOutcome.RepriceRequired);
            var balances = Index(lockedBalances, budget, token);
            if (balances is null || balances.Count != receipt.LocalFence.Buckets.Count)
                return new(CampaignClaimDomainOutcome.RepriceRequired);
            // The balances must be the SAME locked rows as the version snapshot, including nonwinners.
            foreach (var expected in receipt.LocalFence.Buckets)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                if (!balances.TryGetValue(expected.BucketKey, out var balance) || !TryAvailable(balance, out var available)
                    || balance.Version != expected.OwnerVersion || balance.Scale != expected.Scale || balance.Identity != expected.Identity
                    || balance.LimitMode != expected.LimitMode || balance.EffectiveLimitUnits != expected.EffectiveLimitUnits
                    || available != expected.AvailableUnits)
                    return new(CampaignClaimDomainOutcome.RepriceRequired);
            }
            var selectedCampaign = receipt.Winner.CandidateIds[0].CampaignId;
            var movements = receipt.Winner.Calculation.Movements;
            budget.ChargeWork(movements.Count);
            var demands = new List<CampaignClaimFrozenDemand>(movements.Count);
            foreach (var m in movements)
            {
                token.ThrowIfCancellationRequested();
                if (m.Binding.Identity.CampaignId != selectedCampaign || m.Units <= 0 || m.Binding.Identity.WindowStart > now || m.Binding.WindowEnd < receipt.Header.AcceptedUntil)
                    return new(CampaignClaimDomainOutcome.Invalid);
                demands.Add(new(m.Binding.BucketKey, m.Binding.Identity, m.Binding.Scale, m.Units));
            }
            // Empty positive economic plans must not bypass count or accounting.
            if (demands.Count == 0) return new(CampaignClaimDomainOutcome.Invalid);
            var changes = Move(demands, balances, reserve: true, consume: false, budget, token, out var outcome);
            if (changes is null) return new(outcome);
            var state = new CampaignClaimDomainState(claimId, receipt.Header, receipt.Hashes, PromotionClaimStatus.Reserved,
                1, now, receipt.Header.AcceptedUntil, null, null, Array.AsReadOnly(demands.ToArray()));
            return new(CampaignClaimDomainOutcome.Prepared, state, changes);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignClaimDomainOutcome.ResourceLimit);
        }
    }

    /// <summary>Calculate a terminal transition using the exact persisted claim state and owner authority.</summary>
    public static CampaignClaimDomainResult Transition(CampaignClaimDomainState claim, CampaignClaimTerminalAuthority proof,
        IReadOnlyList<CampaignClaimBucketBalance> lockedBalances, DateTimeOffset now,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (claim is null || proof is not { Complete: true, Allowed: true } || string.IsNullOrWhiteSpace(proof.Reference)
                || claim.ClaimId == Guid.Empty || proof.Scope != claim.Header.Scope || proof.ClaimId != claim.ClaimId
                || proof.CheckoutId != claim.Header.CheckoutId || proof.OrderIntentId != claim.Header.OrderIntentId
                || proof.ExpectedVersion != claim.Version || claim.Status != PromotionClaimStatus.Reserved)
                return new(CampaignClaimDomainOutcome.Conflict);
            if (claim.Version != 1 || claim.ConsumedOrderId.HasValue || claim.TerminalAt.HasValue || claim.CreatedAt > now
                || claim.CreatedAt >= claim.ExpiresAt || claim.ExpiresAt != claim.Header.AcceptedUntil || now.UtcTicks % 10 != 0
                || claim.Demands is not { Count: > 0 })
                return new(CampaignClaimDomainOutcome.Invalid);
            var late = now >= claim.ExpiresAt;
            PromotionClaimStatus destination;
            switch (proof.Operation)
            {
                case CampaignClaimDomainOperation.Commit:
                    if (proof.OrderId is null || proof.OrderId == Guid.Empty || proof.OrderEventId is null
                        || proof.OrderEventId == Guid.Empty || proof.ReleaseReason != PromotionClaimReleaseReason.Unspecified)
                        return new(CampaignClaimDomainOutcome.Invalid);
                    if (late && !proof.ExpiryBarrierApproved) return new(CampaignClaimDomainOutcome.Conflict);
                    destination = late ? PromotionClaimStatus.Expired : PromotionClaimStatus.Consumed;
                    break;
                case CampaignClaimDomainOperation.Release:
                    if (proof.OrderId == Guid.Empty || proof.OrderEventId is null || proof.OrderEventId == Guid.Empty
                        || proof.ReleaseReason is not (PromotionClaimReleaseReason.CheckoutCancelled or PromotionClaimReleaseReason.OrderRejected
                            or PromotionClaimReleaseReason.Compensation))
                        return new(CampaignClaimDomainOutcome.Invalid);
                    destination = PromotionClaimStatus.Released;
                    break;
                case CampaignClaimDomainOperation.Expire:
                    if (!late || !proof.ExpiryBarrierApproved || proof.OrderId.HasValue || proof.OrderEventId.HasValue
                        || proof.ReleaseReason != PromotionClaimReleaseReason.Unspecified)
                        return new(CampaignClaimDomainOutcome.Conflict);
                    destination = PromotionClaimStatus.Expired;
                    break;
                default: return new(CampaignClaimDomainOutcome.Invalid);
            }
            var balances = Index(lockedBalances, budget, token);
            if (balances is null || balances.Count != claim.Demands.Count) return new(CampaignClaimDomainOutcome.Invalid);
            var consume = destination == PromotionClaimStatus.Consumed;
            var changes = Move(claim.Demands, balances, reserve: false, consume, budget, token, out var outcome);
            if (changes is null) return new(outcome);
            return new(late && proof.Operation == CampaignClaimDomainOperation.Commit
                ? CampaignClaimDomainOutcome.ExpiredInsteadOfCommit : CampaignClaimDomainOutcome.Prepared,
                claim with { Status = destination, Version = 2, ConsumedOrderId = consume ? proof.OrderId : null, TerminalAt = now }, changes);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignClaimDomainOutcome.ResourceLimit);
        }
    }

    private static Dictionary<string, CampaignClaimBucketBalance>? Index(IReadOnlyList<CampaignClaimBucketBalance> rows,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (rows is null) return null;
        budget.ChargeWork(rows.Count);
        budget.ChargePayload(128L * rows.Count);
        var result = new Dictionary<string, CampaignClaimBucketBalance>(StringComparer.Ordinal);
        foreach (var b in rows)
        {
            token.ThrowIfCancellationRequested();
            if (!TryAvailable(b, out _)) return null;
            budget.ChargePayload(4L * b.BucketKey.Length);
            if (!result.TryAdd(b.BucketKey, b)) return null;
        }
        return result.Count == rows.Count ? result : null;
    }

    private static IReadOnlyList<CampaignClaimBucketChange>? Move(IReadOnlyList<CampaignClaimFrozenDemand> demands,
        Dictionary<string, CampaignClaimBucketBalance> balances, bool reserve, bool consume,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignClaimDomainOutcome outcome)
    {
        outcome = CampaignClaimDomainOutcome.Invalid;
        // Ordered change set is safe to use with the same stable bucket lock order; no changes escape on a bad row.
        budget.ChargeProduct(demands.Count, 2L * (1 + (int)Math.Ceiling(Math.Log2(Math.Max(1, demands.Count)))));
        budget.ChargePayload(128L * demands.Count);
        if (demands.Any(d => d is null || string.IsNullOrWhiteSpace(d.BucketKey))) return null;
        foreach (var d in demands) budget.ChargePayload(4L * d.BucketKey.Length);
        var changes = new List<CampaignClaimBucketChange>(demands.Count);
        string? previous = null;
        foreach (var d in demands.OrderBy(d => d.BucketKey, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (d.Units <= 0 || d.BucketKey == previous || !balances.TryGetValue(d.BucketKey, out var b)
                || d.Identity != b.Identity || d.Scale != b.Scale || b.Version == long.MaxValue || !TryAvailable(b, out var available))
                return null;
            previous = d.BucketKey;
            if (reserve && available.HasValue && d.Units > available.Value)
            {
                outcome = CampaignClaimDomainOutcome.CapacityExceeded;
                return null;
            }
            if (reserve && !HasTerminalHeadroom(b, d.Units))
                return null;
            long reservedDelta = reserve ? d.Units : -d.Units;
            long consumedDelta = consume ? d.Units : 0;
            var next = b with { Reserved = b.Reserved + reservedDelta, Consumed = b.Consumed + consumedDelta, Version = b.Version + 1 };
            if (!TryAvailable(next, out _)) return null;
            changes.Add(new(b, next, reservedDelta, consumedDelta));
        }
        outcome = CampaignClaimDomainOutcome.Prepared;
        return Array.AsReadOnly(changes.ToArray());
    }
}
