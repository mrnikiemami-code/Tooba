namespace Tooba.Order.Contracts.PurchaseVerification;

/// <summary>Stable, whole-checkout cursor; never a count of order lines.</summary>
public sealed record PromotionPurchaseHistoryCursor(Guid CheckoutId);
/// <summary>Authorized internal read; null seller scope means the whole store. The buyer is a UserId.</summary>
public sealed record PromotionPurchaseHistoryQuery(Guid BuyerUserId, string Market, Guid? ExcludedCartId,
    DateTimeOffset Before, IReadOnlyCollection<Guid>? SellerIds, PromotionPurchaseHistoryCursor? After);
/// <summary>Only actual paid, non-cancelled seller orders; currency is the historical currency.</summary>
public sealed record PromotionPurchaseHistoryOrder(Guid SellerOrderId, Guid SellerId, string Currency);
/// <summary>One checkout and its exact selected orders. Buyer contact and order lines never leave Order.</summary>
public sealed record PromotionPurchaseHistoryCheckout(Guid CheckoutId, string Currency,
    IReadOnlyList<PromotionPurchaseHistoryOrder> Orders);
/// <summary>Cursor null means complete. An invalid request is rejected, not an empty history.</summary>
public sealed record PromotionPurchaseHistoryPage(IReadOnlyList<PromotionPurchaseHistoryCheckout> Checkouts,
    PromotionPurchaseHistoryCursor? Next);

/// <summary>Read-only owner boundary, exclusively for a server-authorized Promotion history evaluation.</summary>
public interface IPromotionPurchaseHistoryReader
{
    /// <summary>Reads up to 100 complete checkouts in stable order, without line joins.</summary>
    Task<PromotionPurchaseHistoryPage> ReadPageAsync(PromotionPurchaseHistoryQuery query, CancellationToken token);
}
