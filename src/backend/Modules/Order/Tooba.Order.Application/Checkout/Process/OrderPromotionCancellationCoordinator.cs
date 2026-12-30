using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Only a durable, exactly matched Released v2 receipt is a completed cancellation.</summary>
public sealed record OrderPromotionReleasedReceipt(Guid OperationId, Guid ClaimId, Guid CheckoutId,
    long ClaimVersion, DateTimeOffset ExpiresAt, Guid EventId);

public sealed record OrderPromotionCancellationDecision(OrderPromotionReserveLookup Key, OrderPromotionIntentScope Scope,
    Guid ActorUserId, Guid CustomerId, Guid ReleaseOperationId, Guid CancellationEventId,
    DateTimeOffset ClaimExpiresAt, DateTimeOffset CancelledAt, OrderPromotionReleasedReceipt? Receipt = null)
{
    public bool Matches(OrderPromotionReleasedReceipt? receipt) =>
        receipt is not null && receipt.OperationId == ReleaseOperationId && receipt.ClaimId == Key.ClaimId
        && receipt.CheckoutId == Key.CheckoutId && receipt.ClaimVersion == 2 && receipt.ExpiresAt == ClaimExpiresAt
        && receipt.EventId != Guid.Empty;
    public override string ToString() => nameof(OrderPromotionCancellationDecision);
}

public enum OrderPromotionCancellationOutcome { Unavailable, UnknownOutcome, Released }
public sealed record OrderPromotionCancellationResult(OrderPromotionCancellationOutcome Outcome,
    OrderPromotionReleasedReceipt? Receipt = null);

/// <summary>Order primary. Begin atomically commits an irreversible explicit buyer cancellation
/// before dispatch; Complete accepts only the matching durable release receipt.</summary>
public interface IOrderPromotionCancellationStore
{
    Task<OrderPromotionCancellationDecision?> BeginAsync(OrderPromotionReserveLookup key, CancellationToken token);
    Task<OrderPromotionCancellationDecision?> CompleteAsync(OrderPromotionCancellationDecision expected,
        OrderPromotionReleasedReceipt receipt, CancellationToken token);
}

public interface IOrderPromotionCancellationGateway
{
    Task<OrderPromotionReleasedReceipt?> ReleaseAsync(OrderPromotionCancellationDecision decision, CancellationToken token);
}

/// <summary>Owner-internal use case for an authenticated buyer explicitly cancelling a reserved intent
/// before checkout creation. No implicit cancellation on failure, no public route, no ambient transaction.
/// Same durable operation on retries; absence of a response is not cancellation completion.</summary>
public sealed class OrderPromotionCancellationCoordinator(IEnumerable<IOrderPromotionCancellationStore> stores,
    IEnumerable<IOrderPromotionCancellationGateway> gateways, ICurrentAuthenticatedUser user,
    ICurrentCommerceContext commerce, ILogger<OrderPromotionCancellationCoordinator> logger)
{
    public async Task<OrderPromotionCancellationResult> CancelBeforeCheckoutAsync(OrderPromotionReserveLookup key,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var actor = user.UserId;
        var context = commerce.Current;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null
            && ReferenceEquals(context, commerce.Current) && user.IsAuthenticated && actor is Guid id
            && id != Guid.Empty && user.UserId == actor;
        if (!Current() || key is null || key.OperationId == Guid.Empty || key.IntentId == Guid.Empty
            || key.ClaimId == Guid.Empty || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty)
            return new(OrderPromotionCancellationOutcome.Unavailable);
        var persistence = stores.Take(2).ToArray();
        var dispatch = gateways.Take(2).ToArray();
        if (persistence.Length != 1 || dispatch.Length != 1) return new(OrderPromotionCancellationOutcome.Unavailable);
        try
        {
            var decision = await persistence[0].BeginAsync(key, token);
            if (!Current() || decision is null || decision.Key != key || decision.ActorUserId != actor
                || decision.CustomerId == Guid.Empty || decision.ReleaseOperationId == Guid.Empty
                || decision.CancellationEventId == Guid.Empty)
                return new(OrderPromotionCancellationOutcome.UnknownOutcome);
            if (decision.Receipt is { } replay)
                return decision.Matches(replay) ? new(OrderPromotionCancellationOutcome.Released, replay)
                    : new(OrderPromotionCancellationOutcome.UnknownOutcome);

            // No Order lock is held during this independently authorized Promotion call.
            var receipt = await dispatch[0].ReleaseAsync(decision, token);
            if (!Current() || !decision.Matches(receipt)) return new(OrderPromotionCancellationOutcome.UnknownOutcome);
            var durable = await persistence[0].CompleteAsync(decision, receipt!, token);
            return Current() && durable is not null && (durable with { Receipt = null }) == decision
                && durable.Receipt == receipt
                ? new(OrderPromotionCancellationOutcome.Released, receipt)
                : new(OrderPromotionCancellationOutcome.UnknownOutcome);
        }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion pre-checkout cancellation unresolved: {FailureType}", ex.GetType().Name);
            return new(OrderPromotionCancellationOutcome.UnknownOutcome);
        }
    }
}
