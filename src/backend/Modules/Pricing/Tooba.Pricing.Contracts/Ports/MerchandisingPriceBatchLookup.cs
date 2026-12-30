using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Pricing.Contracts.Ports;

/// <summary>کلید دقیق قیمت کمپین و Offer؛ هر دو بخش در انتخاب قیمت الزام‌آورند.</summary>
public readonly record struct MerchandisingPriceKey(Guid CampaignId, Guid OfferId);

/// <summary>خواندن دسته‌ای قیمت‌ کمپین‌های مرچندایزینگ از Pricing جاری؛ احراز عضویت در Promotion است.</summary>
public interface IMerchandisingPriceBatchLookup
{
    /// <summary>فقط قیمت مؤثر یکتای هر جفت را برمی‌گرداند؛ نبود یا ابهام به قیمت پایه تبدیل نمی‌شود.</summary>
    Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveMerchandisingPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, string market, SalesChannel channel,
        string currency, DateTimeOffset at, CancellationToken token);
}

/// <summary>خواندن دسته‌ای با همان خطای هم‌پوشانی قیمت در Checkout.</summary>
public interface ICheckoutMerchandisingPriceBatchLookup : IMerchandisingPriceBatchLookup
{
    /// <summary>قیمت‌های یکتا را برمی‌گرداند و برای هم‌پوشانی قیمت مؤثر خطا می‌دهد.</summary>
    Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveCheckoutMerchandisingPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, string market, SalesChannel channel,
        string currency, DateTimeOffset at, CancellationToken token);
}
