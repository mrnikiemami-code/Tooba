using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Fresh arithmetic for one gift benefit on a caller-proved selected paid scope.
/// The gift cost is not customer payable reduction; no paid-quantity claim is created here.</summary>
internal sealed record CampaignSelectedGiftRecalculation(CampaignSelectedBenefitId Id,
    CampaignSelectedMerchandiseScope ArithmeticScope, CampaignRewardGiftCalculation Calculation,
    IReadOnlyList<string> RequiredGates, bool ReusesMonetaryTierApplication);

internal enum CampaignSelectedGiftStatus { Unproved, ChoiceRequired, Prepared }

internal sealed record CampaignSelectedGiftResult(CampaignSelectedGiftStatus Status,
    CampaignSelectedGiftRecalculation? Recalculation = null);

/// <summary>One actual Offer supply pool, not a reserved or versioned capacity entry.</summary>
internal sealed record CampaignSelectedGiftDemand(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    CampaignRewardQuantityFact QuantityPolicy, decimal PaidQuantity, decimal AdditionalGiftQuantity,
    decimal AvailableQuantity);

internal sealed record CampaignSelectedGiftAggregate(long ProposedCostMinor,
    IReadOnlyList<CampaignSelectedGiftDemand> Demand);

/// <summary>Exact owner evidence from a future commercial-revision/authority binder.
/// The S11 read sidecar alone is not this evidence and cannot authorize a grant.</summary>
internal sealed record CampaignSelectedGiftOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, CampaignRewardCandidateFacts Facts, IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> Choices,
    bool GrantBindingsComplete, IReadOnlyList<CampaignSelectedGiftGrantBinding> GrantBindings);

internal sealed record CampaignSelectedGiftGrantBinding(Guid BenefitId, Guid RowId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid SupplierPartyId, CampaignCompositionResourceKey Key, string ProofReference);

internal sealed record CampaignSelectedGiftStep(CampaignSelectedGiftRecalculation Recalculation,
    IReadOnlyList<CampaignSelectedQuantitySlice> PaidSlices, IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices)
{
    internal CampaignSelectedBenefitId Id => Recalculation.Id;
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
internal sealed record CampaignSelectedGiftPhasePreview(CampaignSelectedMerchandisePreview Merchandise,
    IReadOnlyList<CampaignSelectedGiftStep> Gifts, CampaignSelectedGiftAggregate Aggregate,
    IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits);

internal sealed record CampaignSelectedGiftPhaseResult(CampaignSelectedGiftPhaseStatus Status,
    CampaignSelectedGiftPhaseReason Reason, CampaignSelectedGiftPhasePreview? Preview = null,
    CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
