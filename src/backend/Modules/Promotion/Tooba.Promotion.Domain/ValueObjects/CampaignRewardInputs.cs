using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Authoritative quantity policy from the same cart read; no display labels or invented unit.</summary>
public sealed record CampaignRewardQuantityFact(Guid UnitOfMeasureId, int DecimalPlaces, decimal? Step,
    QuantityRoundingMode RoundingMode);

/// <summary>Live Offer identity and capability; absent stock means unproved, not zero.</summary>
public sealed record CampaignRewardOfferFact(Guid OfferId, Guid VariantId, Guid SellerId,
    bool SaleCapable, bool GiftEligible, decimal? AvailableQuantity);

/// <summary>Immutable bundle composition relation plus request-local owner fact, not a second paid line.</summary>
public sealed record CampaignRewardComponentFact(Guid OfferId, decimal UnitsPerBundle, CampaignRewardOfferFact? Offer);

/// <summary>Additional owner facts attached to an exact S12 paid line without changing its public DTO.</summary>
public sealed record CampaignRewardPaidLineFacts(Guid LineId, CampaignRewardQuantityFact? Quantity,
    CampaignRewardOfferFact? Offer, IReadOnlyList<CampaignRewardComponentFact>? Components);

/// <summary>Exactly authorized frozen gift terms, with original provenance preserved.</summary>
public sealed record CampaignRewardEffectiveGift(CampaignRewardGiftCommitment Original,
    CampaignRewardGiftCommitment Effective, Guid? SupplierRequestId, Guid? AgreementId,
    string? AgreementFingerprint, int? ProposalVersion);

/// <summary>Request-local metadata. Currency/rounding unavailable stays null; never cached.</summary>
public sealed record CampaignRewardCandidateFacts(int? CurrencyScale, QuantityRoundingMode? RoundingMode,
    IReadOnlyList<CampaignRewardPaidLineFacts> PaidLines, IReadOnlyList<string> UnresolvedGates,
    IReadOnlyList<CampaignRewardEffectiveGift>? Gifts = null);
