namespace Tooba.Catalog.Contracts.Ports;

/// <summary>هویت و رده‌بندی معتبر یک گونه برای ارزیابی خرید؛ null یعنی حقیقت رده‌بندی نامعلوم است.</summary>
public sealed record CatalogPromotionPurchaseFact(
    Guid VariantId, Guid ProductId, Guid? BrandId,
    IReadOnlySet<Guid>? Categories, IReadOnlySet<Guid>? CategoriesWithAncestors);

/// <summary>خواندن دسته‌ای هویت خرید از Catalog جاری، بدون نام نمایشی و بدون خواندن schema ماژول دیگر.</summary>
public interface ICatalogPromotionPurchaseFacts
{
    /// <summary>گونه‌های منتشرشده را برمی‌گرداند؛ هویت نامعتبر در خروجی حضور ندارد.</summary>
    Task<IReadOnlyDictionary<Guid, CatalogPromotionPurchaseFact>> ReadAsync(
        IReadOnlyCollection<Guid> variantIds, CancellationToken token);
}
