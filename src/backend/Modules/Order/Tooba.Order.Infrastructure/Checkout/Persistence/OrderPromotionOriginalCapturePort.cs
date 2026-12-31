using System.Data.Common;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Source-only H0 owner command/reader. Deliberately not registered until the H0 freeze,
/// approved retention/access policy and actual continuation are ready. Neither quote nor any
/// external economic effect is performed here.</summary>
internal sealed class OrderPromotionOriginalCapturePort(OrderPromotionCheckoutCaptureStore store,
    IConfiguration configuration) : IOrderPromotionOriginalCapturePort
{
    internal const string MaximumCaptureBytesSetting = "Order:PromotionCheckout:MaximumCaptureBytes";

    // No invented product limit or unsafe unbounded default. Trusted deployment policy is required.
    private int Budget() => int.TryParse(configuration[MaximumCaptureBytesSetting], NumberStyles.None,
        CultureInfo.InvariantCulture, out var maximum) && maximum > 0 ? maximum : 0;

    public async Task<OrderPromotionOriginalCaptureResult> ReadOriginalAsync(OrderPromotionReserveLookup key,
        Guid actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var budget = Budget();
        if (budget == 0) return Unavailable();
        try
        {
            var original = await store.ReadOwnedAsync(key, actor, budget, token);
            if (original is not null) return Found(original);
            // A null exact read is not affirmative absence. A separate primary probe must prove it.
            return await store.ProveAbsentAsync(key, actor, token)
                ? new(OrderPromotionOriginalCaptureStatus.Absent) : Unavailable();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            token.ThrowIfCancellationRequested();
            return Unavailable(); // Never expose database text or a recipient payload.
        }
    }

    public async Task<OrderPromotionOriginalCaptureResult> CaptureOriginalAsync(
        OrderPromotionCheckoutAcceptanceBinding binding, StorefrontPromotionAcceptanceQuoteCapture capture,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var budget = Budget();
        if (budget == 0) return Unavailable();
        try
        {
            var result = await store.TryStoreOriginalAsync(binding, capture, budget, token);
            if (result.Outcome == OrderPromotionCheckoutCaptureOutcome.Conflict)
                return new(OrderPromotionOriginalCaptureStatus.Conflict);
            return result.Outcome is OrderPromotionCheckoutCaptureOutcome.Stored or OrderPromotionCheckoutCaptureOutcome.Replayed
                && result.Original is { } original ? Found(original) : Unavailable();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            token.ThrowIfCancellationRequested();
            // Unknown write: do not retry with a new key. Recover original independently on the same operation.
            return Unavailable();
        }
    }

    private static OrderPromotionOriginalCaptureResult Found(OriginalOrderPromotionCheckoutCapture original) =>
        new(OrderPromotionOriginalCaptureStatus.Found, new(original.Envelope.Binding, original.Envelope.Capture,
            original.Envelope.CapturedAt, original.Fingerprint));

    private static OrderPromotionOriginalCaptureResult Unavailable() =>
        new(OrderPromotionOriginalCaptureStatus.Unavailable);
}
