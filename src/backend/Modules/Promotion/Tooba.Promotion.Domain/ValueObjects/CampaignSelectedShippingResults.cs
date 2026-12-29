using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Server-only proof of the complete tax-exclusive shipping charge basis of one
/// currency partition. A shipping-draft selection without attributed quotes is NOT this proof.
/// The producer must bind all group quotes and explicit non-shippable rows to the selection proof.</summary>
internal sealed record CampaignSelectedShippingOwnerEvidence(CampaignPolicyScope Scope, CampaignRewardCurrency Currency,
    DateTimeOffset EvaluatedAt, string BaselineFingerprint, CampaignPolicyIdentity Policy, int SalesChannel,
    string SelectionProofReference, CampaignRewardShippingSelection Selection,
    IReadOnlyDictionary<Guid, string> GroupProofReferences);

internal sealed record CampaignSelectedShippingBasis(CampaignRewardShippingSelection Selection,
    IReadOnlyDictionary<Guid, Guid> PaidSellers,
    IReadOnlyDictionary<Guid, CampaignCompositionResourceAuthority> ResourcesByGroup,
    long OriginalChargeMinor, IReadOnlyDictionary<Guid, CampaignRewardShippingGroup> GroupsById,
    IReadOnlyDictionary<Guid, CampaignRewardShippingGroup?> GroupByLine);

internal sealed record CampaignSelectedShippingStep(CampaignSelectedBenefitId Id,
    CampaignRewardShippingProposal Proposal, IReadOnlyList<CampaignSelectedQuantitySlice> ShipmentSlices);

/// <summary>Full partition, including unmatched and zero-charge groups. Only positive
/// awards consume a shipment group; no paid item quantities are consumed by shipping.</summary>
internal sealed record CampaignSelectedShippingGroupBalance(CampaignRewardShippingCharge Charge,
    IReadOnlyList<Guid> PaidLineIds, long RemainingMinor);

internal enum CampaignSelectedShippingPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedShippingPhaseReason
{
    GiftStageBlocked, UnprovedShippingBasis, ShippingCalculationUnproved, SharedShipmentOrderUnproved,
    MissingGateEvidence, ShippingAttributionUnproved, InvariantClaimsUnproved, ResourceExhausted, Prepared
}

/// <summary>Partial selected calculation, not a winning alternative or final order total.
/// Direct payable here is tax-exclusive merchandise plus customer shipping charges;
/// deferred awards, aggregate order cap, funding, capacity and final commitment remain unresolved.</summary>
internal sealed record CampaignSelectedShippingPhasePreview(CampaignSelectedGiftPhasePreview GiftPhase,
    long OriginalShippingMinor, long RemainingShippingMinor, long OriginalDirectPayableMinor, long RemainingDirectPayableMinor,
    IReadOnlyList<CampaignSelectedShippingGroupBalance> Groups, IReadOnlyList<CampaignSelectedShippingStep> Shipping,
    IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits);

internal sealed record CampaignSelectedShippingPhaseResult(CampaignSelectedShippingPhaseStatus Status,
    CampaignSelectedShippingPhaseReason Reason, CampaignSelectedShippingPhasePreview? Preview = null,
    CampaignSelectedGiftPhaseReason? GiftReason = null, CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
