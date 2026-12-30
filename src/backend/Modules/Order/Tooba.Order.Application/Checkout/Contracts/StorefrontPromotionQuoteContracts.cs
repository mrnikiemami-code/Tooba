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
}

/// <summary>Read-only customer projection, not a payable or an accepted plan. Minor units are lossless strings.</summary>
public sealed record StorefrontPromotionQuoteView(Guid CartId, int CartVersion, string Status,
    string? Currency = null, int? CurrencyScale = null, string? ProposalId = null,
    string? MaterialFingerprint = null, DateTimeOffset? ValidUntil = null,
    string? MerchandiseDiscountMinor = null, string? ShippingDiscountMinor = null,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices = null,
    IReadOnlyList<PromotionQuoteGift>? Gifts = null);

/// <summary>Order-owned read-only checkout quote, distinct from the legacy submit contract.</summary>
public interface IStorefrontPromotionQuoteDirectory
{
    Task<Result<StorefrontPromotionQuoteView>> QuotePromotionV2Async(Guid cartId, CartAccess access,
        StorefrontPromotionQuoteInput input, CancellationToken token);
}
