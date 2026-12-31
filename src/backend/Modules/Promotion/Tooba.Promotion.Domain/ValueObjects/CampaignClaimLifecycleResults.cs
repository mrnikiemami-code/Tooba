using System.Numerics;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Lifetime amount/count can exceed bigint even when one accepted movement is a long.
/// PostgreSQL persistence must use exact numeric(38,0), not CLR decimal or a lossy narrowing conversion.</summary>
public sealed record CampaignClaimBucketBalance(string BucketKey, CampaignSelectedMovementIdentity Identity,
    int Scale, string LimitMode, long? EffectiveLimitUnits, BigInteger Reserved, BigInteger Consumed, long Version);

/// <summary>Immutable journal/demand membership, independent of a revision's later cap or publication.
/// The semantic identity and full key must still match the locked bucket on terminal transition.</summary>
public sealed record CampaignClaimFrozenDemand(string BucketKey, CampaignSelectedMovementIdentity Identity,
    int Scale, long Units);

/// <summary>Persisted claim state supplied for validation by the lifecycle policy.</summary>
public sealed record CampaignClaimDomainState(Guid ClaimId, CampaignPlanHeader Header, CampaignPlanHashes Hashes,
    PromotionClaimStatus Status, long Version, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    Guid? ConsumedOrderId, DateTimeOffset? TerminalAt, IReadOnlyList<CampaignClaimFrozenDemand> Demands);

/// <summary>Requested terminal lifecycle operation.</summary>
public enum CampaignClaimDomainOperation
{
    /// <summary>Commit.</summary>
    Commit = 1,
    /// <summary>Release.</summary>
    Release,
    /// <summary>Expire.</summary>
    Expire
}
/// <summary>Typed outcome of the pure claim lifecycle policy.</summary>
public enum CampaignClaimDomainOutcome
{
    /// <summary>Invalid.</summary>
    Invalid,
    /// <summary>Conflict.</summary>
    Conflict,
    /// <summary>Capacity exceeded.</summary>
    CapacityExceeded,
    /// <summary>Reprice required.</summary>
    RepriceRequired,
    /// <summary>Prepared.</summary>
    Prepared,
    /// <summary>Expired instead of commit.</summary>
    ExpiredInsteadOfCommit,
    /// <summary>Resource limit.</summary>
    ResourceLimit
}

/// <summary>Produced by trusted event/lifecycle/expiry-barrier owners, never a request DTO.
/// Replay, authorization and event dedup belong to the atomic receipt handler; this is only a pure transition input.</summary>
public sealed record CampaignClaimTerminalAuthority(bool Complete, bool Allowed, CampaignClaimDomainOperation Operation,
    CampaignPolicyScope Scope, Guid ClaimId, Guid CheckoutId, Guid OrderIntentId, long ExpectedVersion,
    Guid? OrderId, Guid? OrderEventId, PromotionClaimReleaseReason ReleaseReason,
    bool ExpiryBarrierApproved, string Reference);

/// <summary>Domain-calculated versioned capacity delta to persist atomically.</summary>
public sealed record CampaignClaimBucketChange
{
    internal CampaignClaimBucketChange(CampaignClaimBucketBalance Before, CampaignClaimBucketBalance After,
        long ReservedDelta, long ConsumedDelta)
    {
        this.Before = Before;
        this.After = After;
        this.ReservedDelta = ReservedDelta;
        this.ConsumedDelta = ConsumedDelta;
    }

    /// <summary>Domain-calculated before.</summary>
    public CampaignClaimBucketBalance Before { get; internal init; }

    /// <summary>Domain-calculated after.</summary>
    public CampaignClaimBucketBalance After { get; internal init; }

    /// <summary>Domain-calculated reserved delta.</summary>
    public long ReservedDelta { get; internal init; }

    /// <summary>Domain-calculated consumed delta.</summary>
    public long ConsumedDelta { get; internal init; }
}

/// <summary>Domain-issued lifecycle result; changes can only originate in the lifecycle policy.</summary>
public sealed record CampaignClaimDomainResult
{
    /// <summary>Represent an observed persistence rejection, never a prepared transition or economic movement.</summary>
    public static CampaignClaimDomainResult Rejected(CampaignClaimDomainOutcome outcome) =>
        new(outcome is CampaignClaimDomainOutcome.Invalid or CampaignClaimDomainOutcome.Conflict
            or CampaignClaimDomainOutcome.CapacityExceeded or CampaignClaimDomainOutcome.RepriceRequired
            or CampaignClaimDomainOutcome.ResourceLimit ? outcome : CampaignClaimDomainOutcome.Invalid);

    internal CampaignClaimDomainResult(CampaignClaimDomainOutcome Outcome,
        CampaignClaimDomainState? State = null, IReadOnlyList<CampaignClaimBucketChange>? Changes = null)
    {
        this.Outcome = Outcome;
        this.State = State;
        this.Changes = Changes;
    }

    /// <summary>Domain-calculated outcome.</summary>
    public CampaignClaimDomainOutcome Outcome { get; internal init; }

    /// <summary>Domain-calculated state.</summary>
    public CampaignClaimDomainState? State { get; internal init; }

    /// <summary>Domain-calculated changes.</summary>
    public IReadOnlyList<CampaignClaimBucketChange>? Changes { get; internal init; }
}
