using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Application.Checkout.Contracts;

/// <summary>Customer-provided selections only. Prices, actor, currency and shipping charge are resolved by owners.</summary>
public sealed record StorefrontPromotionQuoteInput(int ExpectedCartVersion, Guid? PaymentMethodId = null,
    string? ShippingSelectionRevision = null, IReadOnlyList<CheckoutGiftSelection>? GiftSelections = null,
    Guid? ProtectedCouponReference = null)
{
    public override string ToString() => nameof(StorefrontPromotionQuoteInput);

    // Direct in-process rechecks and the public MediatR boundary use exactly the same shape rules.
    public static bool ValidShippingRevision(string? value) => value is null ||
        (long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
            out var revision) && revision > 0);

    public static bool ValidGiftSelections(IReadOnlyList<CheckoutGiftSelection>? gifts) =>
        gifts is null || (gifts.Count <= 40
            && gifts.All(g => g is not null && g.CampaignId != Guid.Empty && g.RevisionId != Guid.Empty
                && g.BenefitId != Guid.Empty && g.RowId != Guid.Empty && g.EffectiveCommitmentId != Guid.Empty
                && !string.IsNullOrWhiteSpace(g.TermsFingerprint) && g.TermsFingerprint.Length <= 128
                && (g.CompositionFingerprint == null || g.CompositionFingerprint.Length <= 128))
            && gifts.Distinct().Count() == gifts.Count);

    public bool HasValidSelections() => ExpectedCartVersion >= 0 && PaymentMethodId != Guid.Empty
        && ProtectedCouponReference != Guid.Empty && ValidShippingRevision(ShippingSelectionRevision)
        && ValidGiftSelections(GiftSelections);
}

/// <summary>Read-only customer projection, not a payable or an accepted plan. Minor units are lossless strings.</summary>
public sealed record StorefrontPromotionQuoteView(Guid CartId, int CartVersion, string Status,
    string? Currency = null, int? CurrencyScale = null, string? ProposalId = null,
    string? MaterialFingerprint = null, DateTimeOffset? ValidUntil = null,
    string? MerchandiseDiscountMinor = null, string? ShippingDiscountMinor = null,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices = null,
    IReadOnlyList<PromotionQuoteGift>? Gifts = null,
    string? PayableStatus = null, StorefrontPromotionPayableView? Payable = null,
    IReadOnlyList<StorefrontPromotionGiftPresentation>? GiftPresentations = null);

public sealed record StorefrontPromotionGiftPresentation(CheckoutGiftSelection Selection, string Title);

/// <summary>Server-calculated proposal, never a durable acceptance or payment permission.</summary>
public sealed record StorefrontPromotionPayableView(string Fingerprint, DateTimeOffset ValidUntil,
    string MerchandiseNetMinor, string MerchandiseTaxMinor, string ShippingNetMinor, string FinalPayableMinor);

/// <summary>Order-owned read-only checkout quote, distinct from the legacy submit contract.</summary>
public interface IStorefrontPromotionQuoteDirectory
{
    Task<Result<StorefrontPromotionQuoteView>> QuotePromotionV2Async(Guid cartId, CartAccess access,
        StorefrontPromotionQuoteInput input, CancellationToken token);
}

/** Explicit customer acceptance of the displayed proposal; still subject to server revalidation and durable acceptance. */
public sealed record StorefrontPromotionAcceptanceInput(string ProposalId, string PayableFingerprint,
    Guid PaymentMethodId, IReadOnlyList<CheckoutGiftSelection>? GiftSelections = null, Guid? ProtectedCouponReference = null)
{
    public override string ToString() => nameof(StorefrontPromotionAcceptanceInput);
}
