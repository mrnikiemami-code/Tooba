using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

internal enum CampaignSelectedMovementKind { LifetimeBudget = 1, OrderCount, CustomerCount, FunderCost }

/// <summary>Semantic identity excludes revision, so a new revision never resets a lifetime counter.
/// The canonical encoder validates exact typed shape; owner must prove definition and live balance.</summary>
internal sealed record CampaignSelectedMovementIdentity(CampaignSelectedMovementKind Kind, Guid CampaignId,
    string? Currency = null, string? PartyType = null, Guid? ProviderId = null,
    Guid? CustomerId = null, string? Period = null, DateTimeOffset? WindowStart = null);

internal sealed record CampaignSelectedCapacityBinding(CampaignSelectedMovementIdentity Identity,
    CampaignCompositionCandidateId CandidateId, long CommercialRevision, string TermsFingerprint, string PayloadHash,
    string GateProofReference, string BucketKey, int Scale, string LimitMode, long? EffectiveLimitUnits,
    long OwnerVersion, string ProofReference, DateTimeOffset? WindowEnd = null, CampaignCapacityCalendarApproval? Calendar = null,
    CampaignCapacityInitializationProof? Initialization = null);

/// <summary>Explicit local capacity-owner proof of a never-used canonical bucket at the current
/// immutable definition. Absence alone, a successor revision, or an inferred zero is not authority.</summary>
internal sealed record CampaignCapacityInitializationProof(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    Guid CampaignId, Guid RevisionId, long DefinitionVersion, string DefinitionHash, string BucketKey,
    long Version, string Reference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>Bound to the exact invocation. No inferred customer, calendar, usage or unlimited mode.
/// Owner supplies approved calendar and exact window; the pure domain independently validates boundaries.</summary>
internal sealed record CampaignSelectedCapacityOwnerEvidence(bool Complete, CampaignPolicyScope Scope, Guid CartId,
    int CartVersion, DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint,
    CampaignPolicyIdentity Policy, int SalesChannel, Guid? CustomerId, string? CustomerProofReference,
    IReadOnlyList<CampaignSelectedCapacityBinding> Bindings);

internal sealed record CampaignSelectedCapacityMovement(CampaignSelectedCapacityBinding Binding,
    long Units, long? AuthoredLimitUnits, long? AvailableUnits);

internal enum CampaignSelectedCapacityPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedCapacityPhaseReason
{
    CostStageBlocked, CapacitySnapshotUnproved, MovementBindingUnproved, CustomerWindowUnproved,
    SupplyEvidenceUnproved, CapacityExceeded, ResourceExhausted, Prepared
}

/// <summary>Fresh selected arithmetic with exact additional demands and owner-bound movement intent.
/// Unlimited movements are preserved, without an invented finite capacity. No reservation, commitment,
/// stable plan fingerprint or runtime admission until all final material and owner fences are complete.</summary>
internal sealed record CampaignSelectedCapacityPhasePreview(CampaignSelectedCostPhasePreview Calculation,
    CampaignCompositionCapacitySnapshot Capacity, IReadOnlyList<CampaignCompositionAdditionalDemand> AdditionalDemands,
    IReadOnlyList<CampaignSelectedCapacityMovement> Movements, bool HasGrant,
    IReadOnlyList<CampaignCompositionCapacityEntry> UsedEntries);

internal sealed record CampaignSelectedCapacityPhaseResult(CampaignSelectedCapacityPhaseStatus Status,
    CampaignSelectedCapacityPhaseReason Reason, CampaignSelectedCapacityPhasePreview? Preview = null,
    CampaignSelectedCostPhaseReason? CostReason = null);
