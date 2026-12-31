namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Opaque, short-lived binding to the authorized cart/version. Not a reserve, award,
/// coupon identifier, or transferable authorization. Remove means stop supplying the reference;
/// the owner still checks subject, scope, version, expiry and admission on every subsequent use.</summary>
public sealed record PromotionCouponApplyReceipt(Guid Reference, DateTimeOffset ValidUntil)
{
    /// <inheritdoc />
    public override string ToString() => nameof(PromotionCouponApplyReceipt);
}
