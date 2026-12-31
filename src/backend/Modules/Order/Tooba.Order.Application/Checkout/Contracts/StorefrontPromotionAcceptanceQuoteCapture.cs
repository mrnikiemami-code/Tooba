using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Order.Domain.Checkout;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Application.Checkout.Contracts;

/// <summary>
/// S16 H0 internal Order-owned read of the same authoritative S15 quote pass. This is NOT the
/// public quote DTO, a durable accepted intent, a signature, stock hold, grant or permission.
/// Consumer must independently verify actor/scope/acceptance, then persist exact material using
/// an explicit owning command before any external reserve. No fresh quote when recovering an existing operation.
/// </summary>
public interface IStorefrontPromotionAcceptanceQuoteCaptureReader
{
    /// <summary>Read the verified payable and typed source facts from the SAME calculation, or no capture.
    /// Only an authenticated cart owner is eligible for this internal acceptance capture.</summary>
    Task<Result<StorefrontPromotionAcceptanceQuoteCaptureResult>> ReadAcceptanceQuoteAsync(Guid cartId,
        CartAccess access, StorefrontPromotionQuoteInput input, CancellationToken token);
}

/// <summary>The public projection is separate from the in-process material. The latter must never be serialized
/// as a storefront endpoint response. Capture is null for diagnostics, expired/changed selections or missing facts.</summary>
public sealed record StorefrontPromotionAcceptanceQuoteCaptureResult(StorefrontPromotionQuoteView Quote,
    StorefrontPromotionAcceptanceQuoteCapture? Capture)
{
    /// <inheritdoc />
    public override string ToString() => nameof(StorefrontPromotionAcceptanceQuoteCaptureResult);
}

/// <summary>Typed exact facts of the accepted quote candidate. No guest secret, raw coupon or signing material.
/// Shipping evidence is the existing immutable Order plan, not a new rate computation.
/// This in-process capture is not a durable schema; its writer must use a versioned exact codec and original digest.</summary>
public sealed record StorefrontPromotionAcceptanceQuoteCapture(int SchemaVersion, Guid ActorUserId, string Market,
    SalesChannel Channel, DateTimeOffset? CartExpiresAt, PromotionQuoteIdentity Identity, bool IsNoEligible, QuantityRoundingMode OwnerRounding,
    StorefrontPromotionPayableView Payable, long AcceptedPayableMinor,
    IReadOnlyList<StorefrontPromotionCapturedPaidLine> PaidLines,
    IReadOnlyList<StorefrontPromotionCapturedShippingGroup> ShippingGroups, IReadOnlyList<Guid> NonShippablePaidLineIds,
    StorefrontPromotionCapturedDelivery Delivery, IReadOnlyList<CheckoutGiftSelection> GiftSelections,
    Guid? ProtectedCouponReference, PromotionQuoteProposal? OriginalProposal = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(StorefrontPromotionAcceptanceQuoteCapture);
}

/// <summary>Original paid cart line identity from Cart, checked price/quantity facts and original/net/tax
/// from the same S15 payable calculation. A cart reservation ID is only a reference, not proof of ownership/availability.
/// This does not contain H1 accepted benefit allocations or H2 historical owner tax policy/revision;
/// those must come from the actual owner contracts before financial execution.</summary>
public sealed record StorefrontPromotionCapturedPaidLine(Guid CartLineId, Guid SellerPartyId, Guid OfferId,
    Guid CatalogVariantId, Guid PriceId, Guid? MerchandisingCampaignId, Guid? ExistingReservationId,
    decimal Quantity, int QuantityPrecision, decimal UnitAmount, DateTimeOffset QuotedAt,
    long OriginalMinor, long NetMinor, Guid TaxRuleId, string TaxOutcome, decimal TaxRate, long TaxMinor);

/// <summary>Exact original and net shipping money for the already revalidated Order group.
/// Existing Plan carries the complete captured Shipping owner evidence and exact cart line membership.
/// Do not change its original carrier/quote facts to pretend the carrier fee was discounted.</summary>
public sealed record StorefrontPromotionCapturedShippingGroup(OrderShippingGroupPlan Plan,
    long OriginalMinor, long NetMinor);

/// <summary>Authenticated receiver/destination data from the same persisted shipping selection.
/// Sensitive operational data, scoped to Order; do not log or expose through the public quote API.
/// SelectionRevision is bound in Identity and rechecked before publishing this capture.</summary>
public sealed record StorefrontPromotionCapturedDelivery(Guid? SavedAddressId, Guid? CountryId, Guid? AreaId,
    Guid? CityId, Guid? ServiceAreaId, string RecipientName, string FirstName, string LastName,
    string ContactMobile, string ProvinceName, string CityName, string PostalAddress, string PostalCode,
    string? CustomerNote)
{
    /// <inheritdoc />
    public override string ToString() => nameof(StorefrontPromotionCapturedDelivery);
}
