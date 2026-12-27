using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Cart.Contracts.Checkout;

/// <summary>خط خرید واقعی سبد؛ مبلغ نمایشی و تخمین موجودی جزء این قرارداد نیستند.</summary>
public sealed record CartEligibilityLine(Guid LineId, Guid OfferId, Guid VariantId,
    Guid SellerId, decimal Quantity, string? Currency, Guid? MerchandisingCampaignId);

/// <summary>خط واقعی خرید یک نسخه ثابت بسته، فقط به‌وسیله مالک Cart. اجزا خط خرید مستقل نیستند.</summary>
public sealed record CartEligibilityBundleLine(Guid LineId, BundleRevisionKey Key, Guid SellerId,
    decimal Quantity, string? Currency, string CompositionFingerprint);

/// <summary>نمای فقط‌خواندنی سبد فعال پس از احراز دسترسی مالک یا راز مهمان.</summary>
public sealed record CartEligibilitySnapshot(Guid CartId, int Version, Guid? CustomerUserId,
    string Market, SalesChannel Channel, IReadOnlyList<CartEligibilityLine> Lines)
{
    /// <summary>خطوط واقعی بسته در snapshot مالک؛ Cart فعلی که هنوز BundleLine ندارد این مجموعه را خالی می‌دهد.</summary>
    public IReadOnlyList<CartEligibilityBundleLine> BundleLines { get; init; } = [];
}

/// <summary>مرجع مالک سبد برای ارزیابی صلاحیت؛ هیچ نقل‌قول یا سبدی را تغییر نمی‌دهد.</summary>
public interface ICartEligibilitySnapshotReader
{
    /// <summary>سبد فعال و منقضی‌نشده را با احراز دسترسی می‌خواند؛ نبود سبد معتبر یعنی null.</summary>
    Task<CartEligibilitySnapshot?> ReadAsync(Guid cartId, CartAccess access, CancellationToken token);
}
