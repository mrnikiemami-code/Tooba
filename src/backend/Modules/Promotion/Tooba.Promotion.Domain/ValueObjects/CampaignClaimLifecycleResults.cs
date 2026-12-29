using System.Numerics;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Lifetime amount/count can exceed bigint even when one accepted movement is a long.
/// PostgreSQL persistence must use exact numeric(38,0), not CLR decimal or a lossy narrowing conversion.</summary>
internal sealed record CampaignClaimBucketBalance(string BucketKey, CampaignSelectedMovementIdentity Identity,
    int Scale, string LimitMode, long? EffectiveLimitUnits, BigInteger Reserved, BigInteger Consumed, long Version);

/// <summary>Immutable journal/demand membership, independent of a revision's later cap or publication.
/// The semantic identity and full key must still match the locked bucket on terminal transition.</summary>
internal sealed record CampaignClaimFrozenDemand(string BucketKey, CampaignSelectedMovementIdentity Identity,
    int Scale, long Units);

internal sealed record CampaignClaimDomainState(Guid ClaimId, CampaignPlanHeader Header, CampaignPlanHashes Hashes,
    PromotionClaimStatus Status, long Version, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    Guid? ConsumedOrderId, DateTimeOffset? TerminalAt, IReadOnlyList<CampaignClaimFrozenDemand> Demands);

internal enum CampaignClaimDomainOperation { Commit = 1, Release, Expire }
internal enum CampaignClaimDomainOutcome { Invalid, Conflict, CapacityExceeded, RepriceRequired, Prepared, ExpiredInsteadOfCommit, ResourceLimit }

/// <summary>Produced by trusted event/lifecycle/expiry-barrier owners, never a request DTO.
/// Replay, authorization and event dedup belong to the atomic receipt handler; this is only a pure transition input.</summary>
internal sealed record CampaignClaimTerminalAuthority(bool Complete, bool Allowed, CampaignClaimDomainOperation Operation,
    CampaignPolicyScope Scope, Guid ClaimId, Guid CheckoutId, Guid OrderIntentId, long ExpectedVersion,
    Guid? OrderId, Guid? OrderEventId, PromotionClaimReleaseReason ReleaseReason,
    bool ExpiryBarrierApproved, string Reference);

internal sealed record CampaignClaimBucketChange(CampaignClaimBucketBalance Before, CampaignClaimBucketBalance After,
    long ReservedDelta, long ConsumedDelta);

internal sealed record CampaignClaimDomainResult(CampaignClaimDomainOutcome Outcome,
    CampaignClaimDomainState? State = null, IReadOnlyList<CampaignClaimBucketChange>? Changes = null);
