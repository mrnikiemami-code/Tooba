namespace Tooba.Offer.Contracts.Dtos;

/// <summary>
/// ردیف فهرست Offer فروشنده. Product.Price و Product.Stock ندارد.
/// </summary>
public sealed record SellerOfferListItem(
    Guid OfferId,
    Guid CatalogVariantId,
    Guid? ProductId,
    string ProductTitle,
    string? SellerSku,
    string Status,
    string Channel,
    decimal? Amount,
    string Currency,
    decimal AvailableUnits,
    DateTimeOffset? LastUpdatedAt,
    string? SellerDisplayName = null,
    string? VariantCode = null,
    Guid? PrimaryMediaAssetId = null,
    string? BrandName = null,
    string? VariantLabel = null,
    int UnitQuantityDecimalPlaces = 0,
    decimal? UnitQuantityStep = null,
    string? UnitRoundingMode = null,
    Guid? SellerPartyId = null,
    string? OfferRevision = null,
    bool SaleCapable = true,
    bool GiftCapable = false,
    bool UnitQuantityMetadataAvailable = false,
    decimal? GiftAvailableQuantity = null);

/// <summary>
/// جزئیات Offer فروشنده با زمینهٔ فقط‌خواندنی Catalog.
/// </summary>
/// <summary>Server-owned capability flags for the requested surface.</summary>
public sealed record OfferRevisions(string Offer, string Price, string OfferedQuantity);

/// <summary>Server-owned capability flags for the requested surface.</summary>
public sealed record OfferCapabilities(
    bool CanEditPhysicalInventory,
    bool CanEditOfferedQuantity,
    bool CanAssignFulfillment,
    bool CanEditShippingPolicy);

/// <summary>Detail DTO.</summary>
public sealed record SellerOfferDetailPage(
    Guid OfferId,
    Guid SellerPartyId,
    string SellerDisplayName,
    Guid CatalogVariantId,
    Guid? ProductId,
    string ProductTitle,
    string? BrandName,
    string? SellerSku,
    string Status,
    string Channel,
    decimal? Amount,
    string Currency,
    decimal OnHand,
    decimal Reserved,
    decimal AvailableUnits,
    bool CatalogReadOnly,
    string ReturnPolicyChoice = "Default",
    int? CustomReturnWindowDays = null,
    int DefaultReturnWindowDays = 7,
    bool SellerCanOverrideReturnPolicy = true,
    int MinReturnWindowDays = 1,
    int MaxReturnWindowDays = 30,
    bool AllowNonReturnableOffers = true,
    decimal? MinimumOrderQuantity = null,
    decimal? MaximumOrderQuantity = null,
    string? ProductUnitCode = null,
    string? ProductUnitName = null,
    string? ProductUnitShortName = null,
    IReadOnlyList<SellerOfferInventoryLocation>? InventoryLocations = null,
    string? VariantCode = null,
    Guid? PrimaryMediaAssetId = null,
    OfferFulfillmentResponsibility? FulfillmentResponsibility = null,
    Guid? FulfillmentShippingTypeId = null,
    DateTimeOffset? LastUpdatedAt = null,
    string? VariantLabel = null,
    int UnitQuantityDecimalPlaces = 0,
    decimal? UnitQuantityStep = null,
    string? UnitRoundingMode = null,
    string? PriceRevision = null,
    Guid? PriceOperationId = null,
    decimal? OfferedQuantity = null,
    decimal? AllocationHeld = null,
    string? AllocationRevision = null,
    string? OfferRevision = null,
    OfferRevisions? Revisions = null,
    OfferCapabilities? Capabilities = null,
    Guid? PriceId = null,
    IReadOnlyList<OfferPriceView>? Prices = null,
    OfferShippingSelectionMode FulfillmentShippingMode = OfferShippingSelectionMode.Automatic,
    IReadOnlyList<Guid>? FulfillmentShippingMethodIds = null)
{
    /// <summary>Whether the same Offer identity is enabled for sale.</summary>
    public bool SaleCapable { get; init; } = true;

    /// <summary>True only when quantity precision/step was read from the actual Catalog product.</summary>
    public bool UnitQuantityMetadataAvailable { get; init; }

    /// <summary>Current Inventory-owned gift stock; null means unknown, not fabricated zero.</summary>
    public decimal? GiftAvailableQuantity { get; init; }

    /// <summary>Whether the same Offer identity is enabled as a gift.</summary>
    public bool GiftCapable { get; init; }
}

/// <summary>One current base authored price for this offer and currency.</summary>
public sealed record OfferPriceView(
    Guid PriceId,
    string Currency,
    decimal Amount,
    string Revision,
    string Status);

/// <summary>One selectable active system currency from the authoritative reference.</summary>
public sealed record OfferCurrencyOption(
    string Code,
    string EnglishName,
    string NativeName,
    int DecimalPlaces);

/// <summary>یک موقعیت انبار قابل ویرایش برای همان آفر.</summary>
public sealed record SellerOfferInventoryLocation(
    Guid StockItemId,
    Guid LocationId,
    string LocationCode,
    string LocationName,
    decimal OnHand,
    decimal Reserved,
    decimal Available,
    string? Revision = null,
    bool RequiresAdjustmentReason = true);

/// <summary>
/// فرمان باریک به‌روزرسانی seam تجاری فروشنده.
/// </summary>
public sealed record SellerOfferPatchRequest(
    string? SellerSku,
    string? Status,
    string? ReturnPolicyChoice = null,
    int? CustomReturnWindowDays = null,
    decimal? MinimumOrderQuantity = null,
    decimal? MaximumOrderQuantity = null,
    bool ClearOrderQuantityLimits = false,
    string? ExpectedVersion = null);

/// <summary>
/// فرمان تعیین مستقل قابلیت فروش و هدیه برای Offer متعلق به فروشندهٔ احرازشده.
/// </summary>
public sealed record SellerOfferCapabilityWriteRequest(
    bool SaleCapable,
    bool GiftCapable);

/// <summary>
/// فرمان ایجاد Offer روی گونهٔ Catalog؛ Party فروشنده فقط از زمینهٔ احراز می‌آید نه از بدنه.
/// </summary>
public sealed record SellerOfferCreateRequest(
    Guid CatalogVariantId,
    string? SellerSku,
    string? Status,
    string? ReturnPolicyChoice = null,
    int? CustomReturnWindowDays = null,
    decimal? MinimumOrderQuantity = null,
    decimal? MaximumOrderQuantity = null,
    string? RequestId = null,
    string? Channel = null,
    bool GiftOnly = false);

/// <summary>
/// Admin creates a Draft Offer for an explicitly selected seller. The seller id is data input,
/// never a substitute for the admin actor or a seller authorization header.
/// </summary>
public sealed record AdminOfferCreateRequest(
    Guid SellerPartyId,
    Guid CatalogVariantId,
    string? SellerSku,
    string? Status,
    string? ReturnPolicyChoice = null,
    int? CustomReturnWindowDays = null,
    decimal? MinimumOrderQuantity = null,
    decimal? MaximumOrderQuantity = null,
    string? RequestId = null,
    string? Channel = null,
    bool GiftOnly = false);

/// <summary>
/// فرمان نوشتن مبلغ بدون مالیات روی Offer متعلق به همان فروشنده از طریق Pricing.
/// </summary>
public sealed record SellerOfferPriceWriteRequest(
    decimal? Amount,
    string? Currency,
    string? Market,
    string? ExpectedVersion = null,
    Guid? OperationId = null,
    bool Retire = false);

/// <summary>
/// فرمان تنظیم موجودی روی‌دست Offer از طریق Inventory؛ Product.Stock نیست.
/// </summary>
public sealed record SellerOfferInventoryWriteRequest(
    decimal OnHand,
    string? Reason,
    Guid? StockItemId = null,
    string? ExpectedVersion = null,
    Guid? OperationId = null);

/// <summary>Body for explicit platform-fulfilled offered quantity.</summary>
public sealed record SellerOfferAllocationWriteRequest(decimal Quantity, string? ExpectedVersion = null, Guid? OperationId = null);

/// <summary>
/// Body for idempotently provisioning an empty stock position at one active location.
/// </summary>
public sealed record OfferInventoryPositionProvisionRequest(Guid LocationId);
