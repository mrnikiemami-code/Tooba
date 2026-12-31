using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;

namespace Tooba.Order.Application.Checkout.Contracts;

/// <summary>Server-owned draft workflow only. Never grants economic execution or changes composition policy.</summary>
public enum StorefrontPromotionQuoteMode { Legacy = 0, V2 = 2 }

public sealed class StorefrontPromotionCheckoutOptions
{
    public const string SectionName = "Tooba:StorefrontPromotionCheckout";
    public StorefrontPromotionQuoteMode Mode { get; set; } = StorefrontPromotionQuoteMode.Legacy;
    public bool AllowsLegacy => Mode == StorefrontPromotionQuoteMode.Legacy;
    public bool UsesV2 => Mode == StorefrontPromotionQuoteMode.V2;
    public string PublicMode => AllowsLegacy ? "Legacy" : UsesV2 ? "V2" : "Unavailable";
}

/// <summary>Actual cart/version and authorized captured root; no quote, price or acceptance proof.</summary>
public sealed record StorefrontPromotionCheckoutContext(Guid CartId, int CartVersion, string Mode,
    string? ShippingSelectionRevision);

public interface IStorefrontPromotionCheckoutContextDirectory
{
    Task<Result<StorefrontPromotionCheckoutContext>> ReadPromotionCheckoutContextAsync(Guid cartId, CartAccess access,
        CancellationToken token);
}
