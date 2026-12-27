using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Authoritative quantity policy from the same cart read; no display labels or invented unit.</summary>
public sealed record CampaignRewardQuantityFact(Guid UnitOfMeasureId, int DecimalPlaces, decimal? Step,
    QuantityRoundingMode RoundingMode);

/// <summary>Live Offer identity and capability; absent stock means unproved, not zero.</summary>
public sealed record CampaignRewardOfferFact(Guid OfferId, Guid VariantId, Guid SellerId,
    bool SaleCapable, bool GiftEligible, decimal? AvailableQuantity);

/// <summary>Immutable bundle composition relation plus request-local owner fact, not a second paid line.</summary>
public sealed record CampaignRewardComponentFact(Guid OfferId, decimal UnitsPerBundle, CampaignRewardOfferFact? Offer);

/// <summary>Actual Pricing selection provenance; bundle PriceId is immutable, while Offer price has an owner revision.</summary>
public sealed record CampaignRewardPriceFact(Guid PriceId, string Authority, string? OwnerVersion,
    DateTimeOffset ValidFrom, DateTimeOffset? ValidTo, string Currency, int? AuthoredScale,
    Guid? MerchandisingCampaignId, bool ImmutableAuthoredAmount);

/// <summary>Additional owner facts attached to an exact S12 paid line without changing its public DTO.</summary>
public sealed record CampaignRewardPaidLineFacts(Guid LineId, CampaignRewardQuantityFact? Quantity,
    CampaignRewardOfferFact? Offer, IReadOnlyList<CampaignRewardComponentFact>? Components,
    CampaignRewardPriceFact? Price = null);

/// <summary>Exactly authorized frozen gift terms, with original provenance preserved.</summary>
public sealed record CampaignRewardEffectiveGift(CampaignRewardGiftCommitment Original,
    CampaignRewardGiftCommitment Effective, Guid? SupplierRequestId, Guid? AgreementId,
    string? AgreementFingerprint, int? ProposalVersion);

/// <summary>Exact owner component facts for one gift unit or complete pack, not a paid line.</summary>
public sealed record CampaignRewardSupplyComponent(CampaignRewardOfferFact Offer, decimal UnitsPerGift,
    CampaignRewardQuantityFact Quantity, string? FulfillmentResponsibility = null,
    Guid? FulfillmentShippingTypeId = null, long? PhysicalWeightGrams = null);

/// <summary>Read-only gift supply; no allocation, reservation, or repeat calculation.</summary>
public sealed record CampaignRewardGiftSupply(Guid EffectiveCommitmentId, string? CompositionFingerprint,
    IReadOnlyList<CampaignRewardSupplyComponent> Components, string? Blocker,
    Guid? BundleId = null, long? BundleRevision = null);

/// <summary>Request-local metadata. Currency/rounding unavailable stays null; never cached.</summary>
public sealed record CampaignRewardCandidateFacts(int? CurrencyScale, QuantityRoundingMode? RoundingMode,
    IReadOnlyList<CampaignRewardPaidLineFacts> PaidLines, IReadOnlyList<string> UnresolvedGates,
    IReadOnlyList<CampaignRewardEffectiveGift>? Gifts = null,
    IReadOnlyList<CampaignRewardGiftSupply>? GiftSupply = null,
    IReadOnlyDictionary<Guid, decimal>? PaidOfferDemand = null,
    IReadOnlyList<string>? ExecutionGates = null,
    IReadOnlyList<Guid>? EligiblePartnerIds = null,
    CampaignRewardPaidMoneyBasis? PaidMoneyBasis = null);
