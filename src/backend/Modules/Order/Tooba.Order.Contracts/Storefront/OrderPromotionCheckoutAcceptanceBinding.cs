namespace Tooba.Order.Contracts.Storefront;

/// <summary>
/// Owner-produced exact acceptance capture. It is NOT an approval, signature, grant, or payment permission.
/// The independent accepted-plan authority must bind the AcceptanceReference to the exact signed material.
/// </summary>
public sealed record OrderPromotionCheckoutAcceptanceBinding(
    OrderPromotionReserveLookup Key, OrderPromotionIntentScope Scope, Guid ActorUserId,
    int CartVersion, string IdempotencyKey, string ProposalId, string ProposalMaterialFingerprint,
    string PayableFingerprint, string AcceptanceReference, string Currency, int CurrencyScale,
    DateTimeOffset QuoteValidUntil, bool IsNoEligible, OrderPromotionIntentSelections Selections)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionCheckoutAcceptanceBinding);
}

/// <summary>Exact owner-approved plan material for the server-created binding.</summary>
public sealed record OrderPromotionCheckoutPreparedMaterial(OrderPromotionReserveLookup Key,
    int CartVersion, int IntentSchemaVersion, long PolicyVersion, string AcceptedPlanFingerprint,
    OrderPromotionAcceptedMaterial Material)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionCheckoutPreparedMaterial);
}

/// <summary>
/// Independent accepted-plan material authority. It may only return actual owner-approved signed evidence
/// for the supplied binding; it must not sign or approve on behalf of Order or accept client-supplied hashes
/// as evidence. No implementation is registered merely to make a draft checkout payable.
/// </summary>
public interface IOrderPromotionCheckoutPreparedMaterialReader
{
    /// <summary>Reads the exact independently authorized accepted-plan material, or no proof.</summary>
    Task<OrderPromotionCheckoutPreparedMaterial?> ReadPreparedAsync(
        OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token);
}
