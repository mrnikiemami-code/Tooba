using System.Text.Json.Serialization;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Server-only prepared economics and verified S12 decisions, not an award or checkout quote.</summary>
public sealed record CampaignRewardCandidatePreparation(CampaignCartEligibilityDecision Eligibility,
    string Status, CampaignRewardSnapshotTerms? Terms, string? PayloadHash,
    CampaignRewardCandidateFacts? Facts = null,
    IReadOnlyList<CampaignRewardGoodsProposal>? GoodsProposals = null,
    IReadOnlyList<CampaignRewardTierProposal>? TierProposals = null,
    IReadOnlyList<CampaignRewardSetPriceProposal>? SetPriceProposals = null,
    IReadOnlyList<CampaignRewardEconomicBundleProposal>? EconomicBundleProposals = null,
    IReadOnlyList<CampaignRewardGiftProposal>? GiftProposals = null,
    IReadOnlyList<CampaignRewardGiftChoiceProposal>? GiftChoiceProposals = null,
    IReadOnlyList<CampaignRewardShippingProposal>? ShippingProposals = null,
    IReadOnlyList<CampaignRewardCreditProposal>? CreditProposals = null,
    IReadOnlyList<CampaignRewardLoyaltyProposal>? LoyaltyProposals = null,
    CampaignRewardLimitProposal? LimitProposal = null,
    IReadOnlyList<CampaignRewardCostProposal>? CostProposals = null);

/// <summary>Non-economic reward inputs and independent diagnostic proposals from one verified cart version.</summary>
public sealed record CampaignRewardBatchPreparation(CampaignCartEligibilityPreview Eligibility,
    IReadOnlyList<CampaignRewardCandidatePreparation> Candidates,
    CampaignRewardGiftChoiceStatus? GiftChoiceRequestStatus = null,
    string? RequestStatus = null, CampaignCompositionEvidence? Composition = null,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? ChoiceRequirements = null,
    CampaignCompositionBatchProjection? CompositionProjection = null,
    [property: JsonIgnore] CampaignCouponBinding? VerifiedCoupon = null);

/// <summary>Internal use case; customer identity is resolved by the MediatR handler.</summary>
public interface ICampaignRewardBatchReader
{
    /// <summary>Prepares version-bound terms once without recomputing S12 or granting a reward.</summary>
    Task<CampaignRewardBatchPreparation> ReadAsync(Guid cartId, Guid? authenticatedUserId, string? guestSecret,
        CampaignSelectedPaymentMethod? selectedPayment, CancellationToken token);
}

/// <summary>Internal targeted choice re-evaluation; never accepts previously computed economics
/// and never uses a preview as current authority. S15 owns public selection transport.</summary>
public interface ICampaignRewardGiftChoiceBatchReader
{
    /// <summary>Re-evaluates the specified choice using current authorized cart and immutable campaign facts.</summary>
    Task<CampaignRewardBatchPreparation> ReadWithGiftChoiceAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment,
        CampaignRewardGiftChoiceRequest request, CancellationToken token);
}


/// <summary>Complete version-bound S14 preparation using the shared S12/S13 work budget and final fence.</summary>
public interface ICampaignFullRewardBatchReader
{
    /// <summary>آماده‌سازی یکپارچه همه کمپین‌ها و انتخاب‌های صریح هدیه برای نسخه مشخص سبد، بدون اعطای منفعت.</summary>
    Task<CampaignRewardBatchPreparation> ReadCompleteAsync(Guid cartId, int expectedCartVersion,
        Guid? authenticatedUserId, string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment,
        IReadOnlyList<CheckoutGiftSelection>? selections, CancellationToken token,
        long? shippingSelectionRevision = null, Guid? protectedCouponReference = null);
}
