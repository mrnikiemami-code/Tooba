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
