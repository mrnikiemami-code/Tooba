using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Fresh arithmetic for one gift benefit on a caller-proved selected paid scope.
/// The gift cost is not customer payable reduction; no paid-quantity claim is created here.</summary>
public sealed record CampaignSelectedGiftRecalculation
{
    internal CampaignSelectedGiftRecalculation(CampaignSelectedBenefitId Id,
        CampaignSelectedMerchandiseScope ArithmeticScope, CampaignRewardGiftCalculation Calculation,
        IReadOnlyList<string> RequiredGates, bool ReusesMonetaryTierApplication)
    {
        this.Id = Id;
        this.ArithmeticScope = ArithmeticScope;
        this.Calculation = Calculation;
        this.RequiredGates = RequiredGates;
        this.ReusesMonetaryTierApplication = ReusesMonetaryTierApplication;
    }

    /// <summary>Domain-calculated id.</summary>
    public CampaignSelectedBenefitId Id { get; internal init; }

    /// <summary>Domain-calculated arithmetic scope.</summary>
    public CampaignSelectedMerchandiseScope ArithmeticScope { get; internal init; }

    /// <summary>Domain-calculated calculation.</summary>
    public CampaignRewardGiftCalculation Calculation { get; internal init; }

    /// <summary>Domain-calculated required gates.</summary>
    public IReadOnlyList<string> RequiredGates { get; internal init; }

    /// <summary>Domain-calculated reuses monetary tier application.</summary>
    public bool ReusesMonetaryTierApplication { get; internal init; }
}

internal enum CampaignSelectedGiftStatus { Unproved, ChoiceRequired, Prepared }

internal sealed record CampaignSelectedGiftResult(CampaignSelectedGiftStatus Status,
    CampaignSelectedGiftRecalculation? Recalculation = null);

/// <summary>One actual Offer supply pool, not a reserved or versioned capacity entry.</summary>
public sealed record CampaignSelectedGiftDemand
{
    internal CampaignSelectedGiftDemand(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
        CampaignRewardQuantityFact QuantityPolicy, decimal PaidQuantity, decimal AdditionalGiftQuantity,
        decimal AvailableQuantity)
    {
        this.OfferId = OfferId;
        this.VariantId = VariantId;
        this.SupplierPartyId = SupplierPartyId;
        this.QuantityPolicy = QuantityPolicy;
        this.PaidQuantity = PaidQuantity;
        this.AdditionalGiftQuantity = AdditionalGiftQuantity;
        this.AvailableQuantity = AvailableQuantity;
    }

    /// <summary>Domain-calculated offer id.</summary>
    public Guid OfferId { get; internal init; }

    /// <summary>Domain-calculated variant id.</summary>
    public Guid VariantId { get; internal init; }

    /// <summary>Domain-calculated supplier party id.</summary>
    public Guid SupplierPartyId { get; internal init; }

    /// <summary>Domain-calculated quantity policy.</summary>
    public CampaignRewardQuantityFact QuantityPolicy { get; internal init; }

    /// <summary>Domain-calculated paid quantity.</summary>
    public decimal PaidQuantity { get; internal init; }

    /// <summary>Domain-calculated additional gift quantity.</summary>
    public decimal AdditionalGiftQuantity { get; internal init; }

    /// <summary>Domain-calculated available quantity.</summary>
    public decimal AvailableQuantity { get; internal init; }
}

/// <summary>Read-only Domain calculation material for gift aggregate; not an independent economic authorization.</summary>
public sealed record CampaignSelectedGiftAggregate
{
    internal CampaignSelectedGiftAggregate(long ProposedCostMinor,
        IReadOnlyList<CampaignSelectedGiftDemand> Demand)
    {
        this.ProposedCostMinor = ProposedCostMinor;
        this.Demand = Demand;
    }

    /// <summary>Domain-calculated proposed cost minor.</summary>
    public long ProposedCostMinor { get; internal init; }

    /// <summary>Domain-calculated demand.</summary>
    public IReadOnlyList<CampaignSelectedGiftDemand> Demand { get; internal init; }
}

/// <summary>Exact owner evidence from a future commercial-revision/authority binder.
/// The S11 read sidecar alone is not this evidence and cannot authorize a grant.</summary>
public sealed record CampaignSelectedGiftOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, CampaignRewardCandidateFacts Facts, IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> Choices,
    bool GrantBindingsComplete, IReadOnlyList<CampaignSelectedGiftGrantBinding> GrantBindings);

/// <summary>Owner-read binding between a gift benefit, its original commitment and its effective resource.</summary>
public sealed record CampaignSelectedGiftGrantBinding(Guid BenefitId, Guid RowId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid SupplierPartyId, CampaignCompositionResourceKey Key, string ProofReference);

/// <summary>Read-only Domain calculation material for gift step; not an independent economic authorization.</summary>
public sealed record CampaignSelectedGiftStep
{
    internal CampaignSelectedGiftStep(CampaignSelectedGiftRecalculation Recalculation,
        IReadOnlyList<CampaignSelectedQuantitySlice> PaidSlices, IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices)
    {
        this.Recalculation = Recalculation;
        this.PaidSlices = PaidSlices;
        this.GrantSlices = GrantSlices;
    }

    /// <summary>Domain-calculated recalculation.</summary>
    public CampaignSelectedGiftRecalculation Recalculation { get; internal init; }

    /// <summary>Domain-calculated paid slices.</summary>
    public IReadOnlyList<CampaignSelectedQuantitySlice> PaidSlices { get; internal init; }

    /// <summary>Domain-calculated grant slices.</summary>
    public IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices { get; internal init; }


    /// <summary>The bound selected benefit identity.</summary>
    public CampaignSelectedBenefitId Id => Recalculation.Id;
}

internal enum CampaignSelectedGiftPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedGiftPhaseReason
{
    MerchandiseBlocked, UnprovedGiftEvidence, MissingOrStalePolicy, SameGiftOrderUnproved, ResidualQuantityUnproved,
    GiftCalculationUnproved, ChoiceRequired, MissingGateEvidence, GiftConsumptionUnproved, GrantResourceUnproved,
    GiftDemandUnproved, InvariantClaimsUnproved, ResourceExhausted, Prepared
}

/// <summary>Partial execution only; shipping, deferred credit/loyalty, funding, versioned
/// capacity, order caps, and final commitment still prevent economic execution.</summary>
public sealed record CampaignSelectedGiftPhasePreview
{
    internal CampaignSelectedGiftPhasePreview(CampaignSelectedMerchandisePreview Merchandise,
        IReadOnlyList<CampaignSelectedGiftStep> Gifts, CampaignSelectedGiftAggregate Aggregate,
        IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits)
    {
        this.Merchandise = Merchandise;
        this.Gifts = Gifts;
        this.Aggregate = Aggregate;
        this.DeferredBenefits = DeferredBenefits;
    }

    /// <summary>Domain-calculated merchandise.</summary>
    public CampaignSelectedMerchandisePreview Merchandise { get; internal init; }

    /// <summary>Domain-calculated gifts.</summary>
    public IReadOnlyList<CampaignSelectedGiftStep> Gifts { get; internal init; }

    /// <summary>Domain-calculated aggregate.</summary>
    public CampaignSelectedGiftAggregate Aggregate { get; internal init; }

    /// <summary>Domain-calculated deferred benefits.</summary>
    public IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits { get; internal init; }
}

internal sealed record CampaignSelectedGiftPhaseResult(CampaignSelectedGiftPhaseStatus Status,
    CampaignSelectedGiftPhaseReason Reason, CampaignSelectedGiftPhasePreview? Preview = null,
    CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
