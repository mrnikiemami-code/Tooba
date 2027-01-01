using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Order.Domain.Checkout;

/// <summary>Exact owner-verified inputs to the V2 aggregate factory. These are not authority to
/// execute: Order Infrastructure must independently obtain and bind original H0/H1/H2 and physical facts.</summary>
public sealed record OrderAcceptedV2LineFacts(Guid OrderLineId, Guid SellerOrderId, Guid SellerPartyId,
    Guid OfferId, Guid VariantId, Guid ReferencePriceId, bool IsGift, bool IsBundle,
    Guid UnitOfMeasureId, string UnitCode, string UnitDisplay, int QuantityScale, long QuantityScaled, long? StepScaled,
    decimal UnitPrice, string Currency, int CurrencyScale, long OriginalMinor, long DiscountMinor, long NetMinor,
    Guid TaxRuleId, string TaxOutcome, decimal TaxRate, long TaxMinor, long DutyMinor,
    Guid? ReservationId, Guid? CategoryId, bool IsReturnable, int ReturnWindowDays,
    string ReturnPolicySource, string ReturnPolicyLabel, DateTimeOffset AcceptedAt);

/// <summary>Original shipping owner plan plus independently mapped exact Order line membership and
/// separately accepted customer net charge. Original owner evidence is never rewritten.</summary>
public sealed record OrderAcceptedV2ShippingMaterial(OrderShippingGroupPlan OriginalPlan,
    IReadOnlyList<Guid> OrderLineIds, long NetMinor);

/// <summary>Domain output of an exact V2 shipping materialization; net is distinct from original
/// group charges. No carrier call or shipping price calculation.</summary>
public sealed record OrderAcceptedV2ShippingResult(IReadOnlyList<OrderShippingGroup> Groups, decimal NetAmount);

/// <summary>Actual owning checkout inputs; no policy or owner defaults. Buyer/order mode and
/// recipient facts must come from independent verified owner sources.</summary>
public sealed record OrderAcceptedV2CheckoutFacts(Guid CheckoutId, string IdempotencyKey, Guid CartId,
    OrderMode Mode, Guid BuyerPartyId, Guid ActorUserId, string Market, string Currency, SalesChannel Channel,
    int CurrencyScale, long AcceptedPayableMinor, DateTimeOffset CreatedAt,
    string RecipientName, string ContactMobile, string ProvinceName, string CityName, string PostalAddress,
    string PostalCode, string CustomerNote, string RecipientFirstName, string RecipientLastName);

/// <summary>Lossless scale conversion only. No rounding policy is selected or applied here.</summary>
public static class OrderAcceptedV2Amounts
{
    public static decimal Money(long minor, int scale)
    {
        if (minor < 0 || scale is < 0 or > 4) throw new ContractOperationException("order.v2.material.invalid");
        var factor = 1m;
        for (var i = 0; i < scale; i++) factor *= 10m;
        return minor / factor;
    }

    public static decimal Quantity(long scaled, int scale)
    {
        if (scaled <= 0 || scale is < 0 or > 6) throw new ContractOperationException("order.v2.material.invalid");
        var factor = 1m;
        for (var i = 0; i < scale; i++) factor *= 10m;
        return scaled / factor;
    }
}
