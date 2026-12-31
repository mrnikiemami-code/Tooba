using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Server-only proof of the complete tax-exclusive shipping charge basis of one
/// currency partition. A shipping-draft selection without attributed quotes is NOT this proof.
/// The producer must bind all group quotes and explicit non-shippable rows to the selection proof.</summary>
public sealed record CampaignSelectedShippingOwnerEvidence(CampaignPolicyScope Scope, CampaignRewardCurrency Currency,
    DateTimeOffset EvaluatedAt, string BaselineFingerprint, CampaignPolicyIdentity Policy, int SalesChannel,
    string SelectionProofReference, CampaignRewardShippingSelection Selection,
    IReadOnlyDictionary<Guid, string> GroupProofReferences);

internal sealed record CampaignSelectedShippingBasis(CampaignRewardShippingSelection Selection,
    IReadOnlyDictionary<Guid, Guid> PaidSellers,
    IReadOnlyDictionary<Guid, CampaignCompositionResourceAuthority> ResourcesByGroup,
    long OriginalChargeMinor, IReadOnlyDictionary<Guid, CampaignRewardShippingGroup> GroupsById,
    IReadOnlyDictionary<Guid, CampaignRewardShippingGroup?> GroupByLine);

/// <summary>Read-only Domain calculation material for shipping step; not an independent economic authorization.</summary>
public sealed record CampaignSelectedShippingStep
{
    internal CampaignSelectedShippingStep(CampaignSelectedBenefitId Id,
        CampaignRewardShippingProposal Proposal, IReadOnlyList<CampaignSelectedQuantitySlice> ShipmentSlices)
    {
        this.Id = Id;
        this.Proposal = Proposal;
        this.ShipmentSlices = ShipmentSlices;
    }

    /// <summary>Domain-calculated id.</summary>
    public CampaignSelectedBenefitId Id { get; internal init; }

    /// <summary>Domain-calculated proposal.</summary>
    public CampaignRewardShippingProposal Proposal { get; internal init; }

    /// <summary>Domain-calculated shipment slices.</summary>
    public IReadOnlyList<CampaignSelectedQuantitySlice> ShipmentSlices { get; internal init; }
}

/// <summary>Full partition, including unmatched and zero-charge groups. Only positive
/// awards consume a shipment group; no paid item quantities are consumed by shipping.</summary>
public sealed record CampaignSelectedShippingGroupBalance
{
    internal CampaignSelectedShippingGroupBalance(CampaignRewardShippingCharge Charge,
        IReadOnlyList<Guid> PaidLineIds, long RemainingMinor)
    {
        this.Charge = Charge;
        this.PaidLineIds = PaidLineIds;
        this.RemainingMinor = RemainingMinor;
    }

    /// <summary>Domain-calculated charge.</summary>
    public CampaignRewardShippingCharge Charge { get; internal init; }

    /// <summary>Domain-calculated paid line ids.</summary>
    public IReadOnlyList<Guid> PaidLineIds { get; internal init; }

    /// <summary>Domain-calculated remaining minor.</summary>
    public long RemainingMinor { get; internal init; }
}

internal enum CampaignSelectedShippingPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedShippingPhaseReason
{
    GiftStageBlocked, UnprovedShippingBasis, ShippingCalculationUnproved, SharedShipmentOrderUnproved,
    MissingGateEvidence, ShippingAttributionUnproved, InvariantClaimsUnproved, ResourceExhausted, Prepared
}

/// <summary>Partial selected calculation, not a winning alternative or final order total.
/// Direct payable here is tax-exclusive merchandise plus customer shipping charges;
/// deferred awards, aggregate order cap, funding, capacity and final commitment remain unresolved.</summary>
public sealed record CampaignSelectedShippingPhasePreview
{
    internal CampaignSelectedShippingPhasePreview(CampaignSelectedGiftPhasePreview GiftPhase,
        long OriginalShippingMinor, long RemainingShippingMinor, long OriginalDirectPayableMinor, long RemainingDirectPayableMinor,
        IReadOnlyList<CampaignSelectedShippingGroupBalance> Groups, IReadOnlyList<CampaignSelectedShippingStep> Shipping,
        IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits)
    {
        this.GiftPhase = GiftPhase;
        this.OriginalShippingMinor = OriginalShippingMinor;
        this.RemainingShippingMinor = RemainingShippingMinor;
        this.OriginalDirectPayableMinor = OriginalDirectPayableMinor;
        this.RemainingDirectPayableMinor = RemainingDirectPayableMinor;
        this.Groups = Groups;
        this.Shipping = Shipping;
        this.DeferredBenefits = DeferredBenefits;
    }

    /// <summary>Domain-calculated gift phase.</summary>
    public CampaignSelectedGiftPhasePreview GiftPhase { get; internal init; }

    /// <summary>Domain-calculated original shipping minor.</summary>
    public long OriginalShippingMinor { get; internal init; }

    /// <summary>Domain-calculated remaining shipping minor.</summary>
    public long RemainingShippingMinor { get; internal init; }

    /// <summary>Domain-calculated original direct payable minor.</summary>
    public long OriginalDirectPayableMinor { get; internal init; }

    /// <summary>Domain-calculated remaining direct payable minor.</summary>
    public long RemainingDirectPayableMinor { get; internal init; }

    /// <summary>Domain-calculated groups.</summary>
    public IReadOnlyList<CampaignSelectedShippingGroupBalance> Groups { get; internal init; }

    /// <summary>Domain-calculated shipping.</summary>
    public IReadOnlyList<CampaignSelectedShippingStep> Shipping { get; internal init; }

    /// <summary>Domain-calculated deferred benefits.</summary>
    public IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits { get; internal init; }
}

internal sealed record CampaignSelectedShippingPhaseResult(CampaignSelectedShippingPhaseStatus Status,
    CampaignSelectedShippingPhaseReason Reason, CampaignSelectedShippingPhasePreview? Preview = null,
    CampaignSelectedGiftPhaseReason? GiftReason = null, CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
