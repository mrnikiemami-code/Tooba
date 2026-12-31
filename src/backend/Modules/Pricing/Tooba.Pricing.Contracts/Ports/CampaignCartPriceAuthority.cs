using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Pricing.Contracts.Ports;

/// <summary>
/// مرجع قیمت کمپین مرچندایزینگ برای Cart/Checkout؛ مبلغ را از AuthoredPrice کمپین می‌خواند نه از کلاینت.
/// اگر کمپین واجد شرایط نباشد null برمی‌گرداند تا فراخواننده به قیمت Base برگردد.
/// </summary>
public interface ICampaignCartPriceAuthority
{
    /// <summary>
    /// قیمت کمپین واجد شرایط را برای Offer در Market/Channel/Currency/At برمی‌گرداند.
    /// </summary>
    Task<PriceQuote?> TryResolveEligibleCampaignPriceAsync(
        Guid merchandisingCampaignId,
        Guid offerId,
        string market,
        SalesChannel channel,
        string currency,
        DateTimeOffset at,
        CancellationToken cancellationToken);
}

/// <summary>خواندن دسته‌ای قیمت کمپین با همان مالک احراز عضویت در کمپین.</summary>
public interface ICampaignCartPriceBatchAuthority : ICampaignCartPriceAuthority
{
    /// <summary>قیمت مؤثر جفت‌های مجاز را با هویت‌های خوانده‌شده از مالک Offer برمی‌گرداند.</summary>
    Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveEligibleCheckoutPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, IReadOnlyDictionary<Guid, OfferReference> offerFacts,
        string market, SalesChannel channel, string currency, DateTimeOffset at, CancellationToken token);
}
