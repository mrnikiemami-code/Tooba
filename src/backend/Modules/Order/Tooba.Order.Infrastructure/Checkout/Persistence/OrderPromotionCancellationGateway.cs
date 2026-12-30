using Tooba.Order.Application.Checkout.Process;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Real Promotion CQRS contract, no foreign persistence. Retry/recovery of the exact
/// stored event and operation never creates a second release.</summary>
internal sealed class OrderPromotionCancellationGateway(IEnumerable<IPromotionClaimsV2> providers)
    : IOrderPromotionCancellationGateway
{
    public async Task<OrderPromotionReleasedReceipt?> ReleaseAsync(OrderPromotionCancellationDecision decision,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (decision is null || decision.Receipt is not null || System.Transactions.Transaction.Current is not null) return null;
        var selected = providers.Take(2).ToArray();
        if (selected.Length != 1) return null;
        var result = await selected[0].ReleaseAsync(new(decision.ReleaseOperationId, decision.Key.ClaimId,
            decision.Key.CheckoutId, 1, decision.Key.IntentId, null, decision.CancellationEventId,
            PromotionClaimReleaseReason.CheckoutCancelled), token);
        var receipt = result.IsSuccess ? Project(decision, result.Value) : null;
        if (receipt is not null) return receipt;
        var recovered = await selected[0].GetAsync(new(decision.Key.CheckoutId, decision.Key.CartId,
            OperationId: decision.ReleaseOperationId), token);
        return recovered.IsSuccess ? Project(decision, recovered.Value.Receipt) : null;
    }

    internal static OrderPromotionReleasedReceipt? Project(OrderPromotionCancellationDecision decision, PromotionClaimReceipt? receipt)
    {
        if (receipt is not { RejectionCode: null, EventId: Guid evt, Claim: { Status: PromotionClaimStatus.Released, Version: 2 } claim }
            || claim.ClaimId != receipt.ClaimId) return null;
        var projected = new OrderPromotionReleasedReceipt(receipt.OperationId, receipt.ClaimId,
            claim.CheckoutId, claim.Version, claim.ExpiresAt, evt);
        return decision.Matches(projected) ? projected : null;
    }
}
