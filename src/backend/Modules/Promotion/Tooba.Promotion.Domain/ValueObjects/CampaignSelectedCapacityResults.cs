using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Typed semantic identity of a capacity movement.</summary>
public enum CampaignSelectedMovementKind
{
    /// <summary>Lifetime budget.</summary>
    LifetimeBudget = 1,
    /// <summary>Order count.</summary>
    OrderCount,
    /// <summary>Customer count.</summary>
    CustomerCount,
    /// <summary>Funder cost.</summary>
    FunderCost
}

/// <summary>Semantic identity excludes revision, so a new revision never resets a lifetime counter.
/// The canonical encoder validates exact typed shape; owner must prove definition and live balance.</summary>
public sealed record CampaignSelectedMovementIdentity(CampaignSelectedMovementKind Kind, Guid CampaignId,
    string? Currency = null, string? PartyType = null, Guid? ProviderId = null,
    Guid? CustomerId = null, string? Period = null, DateTimeOffset? WindowStart = null);

/// <summary>Owner-read binding between a selected demand and the exact canonical capacity bucket.</summary>
public sealed record CampaignSelectedCapacityBinding(CampaignSelectedMovementIdentity Identity,
    CampaignCompositionCandidateId CandidateId, long CommercialRevision, string TermsFingerprint, string PayloadHash,
    string GateProofReference, string BucketKey, int Scale, string LimitMode, long? EffectiveLimitUnits,
    long OwnerVersion, string ProofReference, DateTimeOffset? WindowEnd = null, CampaignCapacityCalendarApproval? Calendar = null,
    CampaignCapacityInitializationProof? Initialization = null);

/// <summary>Explicit local capacity-owner proof of a never-used canonical bucket at the current
/// immutable definition. Absence alone, a successor revision, or an inferred zero is not authority.</summary>
public sealed record CampaignCapacityInitializationProof(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    Guid CampaignId, Guid RevisionId, long DefinitionVersion, string DefinitionHash, string BucketKey,
    long Version, string Reference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>Bound to the exact invocation. No inferred customer, calendar, usage or unlimited mode.
/// Owner supplies approved calendar and exact window; the pure domain independently validates boundaries.</summary>
public sealed record CampaignSelectedCapacityOwnerEvidence(bool Complete, CampaignPolicyScope Scope, Guid CartId,
    int CartVersion, DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint,
    CampaignPolicyIdentity Policy, int SalesChannel, Guid? CustomerId, string? CustomerProofReference,
    IReadOnlyList<CampaignSelectedCapacityBinding> Bindings);

/// <summary>Read-only Domain calculation material for capacity movement; not an independent economic authorization.</summary>
public sealed record CampaignSelectedCapacityMovement
{
    internal CampaignSelectedCapacityMovement(CampaignSelectedCapacityBinding Binding,
        long Units, long? AuthoredLimitUnits, long? AvailableUnits)
    {
        this.Binding = Binding;
        this.Units = Units;
        this.AuthoredLimitUnits = AuthoredLimitUnits;
        this.AvailableUnits = AvailableUnits;
    }

    /// <summary>Domain-calculated binding.</summary>
    public CampaignSelectedCapacityBinding Binding { get; internal init; }

    /// <summary>Domain-calculated units.</summary>
    public long Units { get; internal init; }

    /// <summary>Domain-calculated authored limit units.</summary>
    public long? AuthoredLimitUnits { get; internal init; }

    /// <summary>Domain-calculated available units.</summary>
    public long? AvailableUnits { get; internal init; }
}

internal enum CampaignSelectedCapacityPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedCapacityPhaseReason
{
    CostStageBlocked, CapacitySnapshotUnproved, MovementBindingUnproved, CustomerWindowUnproved,
    SupplyEvidenceUnproved, CapacityExceeded, ResourceExhausted, Prepared
}

/// <summary>Fresh selected arithmetic with exact additional demands and owner-bound movement intent.
/// Unlimited movements are preserved, without an invented finite capacity. No reservation, commitment,
/// stable plan fingerprint or runtime admission until all final material and owner fences are complete.</summary>
public sealed record CampaignSelectedCapacityPhasePreview
{
    internal CampaignSelectedCapacityPhasePreview(CampaignSelectedCostPhasePreview Calculation,
        CampaignCompositionCapacitySnapshot Capacity, IReadOnlyList<CampaignCompositionAdditionalDemand> AdditionalDemands,
        IReadOnlyList<CampaignSelectedCapacityMovement> Movements, bool HasGrant,
        IReadOnlyList<CampaignCompositionCapacityEntry> UsedEntries)
    {
        this.Calculation = Calculation;
        this.Capacity = Capacity;
        this.AdditionalDemands = AdditionalDemands;
        this.Movements = Movements;
        this.HasGrant = HasGrant;
        this.UsedEntries = UsedEntries;
    }

    /// <summary>Domain-calculated calculation.</summary>
    public CampaignSelectedCostPhasePreview Calculation { get; internal init; }

    /// <summary>Domain-calculated capacity.</summary>
    public CampaignCompositionCapacitySnapshot Capacity { get; internal init; }

    /// <summary>Domain-calculated additional demands.</summary>
    public IReadOnlyList<CampaignCompositionAdditionalDemand> AdditionalDemands { get; internal init; }

    /// <summary>Domain-calculated movements.</summary>
    public IReadOnlyList<CampaignSelectedCapacityMovement> Movements { get; internal init; }

    /// <summary>Domain-calculated has grant.</summary>
    public bool HasGrant { get; internal init; }

    /// <summary>Domain-calculated used entries.</summary>
    public IReadOnlyList<CampaignCompositionCapacityEntry> UsedEntries { get; internal init; }
}

internal sealed record CampaignSelectedCapacityPhaseResult(CampaignSelectedCapacityPhaseStatus Status,
    CampaignSelectedCapacityPhaseReason Reason, CampaignSelectedCapacityPhasePreview? Preview = null,
    CampaignSelectedCostPhaseReason? CostReason = null);
