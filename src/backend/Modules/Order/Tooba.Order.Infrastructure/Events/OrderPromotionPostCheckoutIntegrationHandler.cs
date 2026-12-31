using Tooba.BuildingBlocks;
using Tooba.Order.Infrastructure.Checkout.Persistence;

namespace Tooba.Order.Infrastructure.Events;

/// <summary>At-least-once owner consumption: the exact Order ledger receipt is the inbox/dedup
/// fence. Unknown outcomes must propagate so existing outbox/consumer retry is not acknowledged.
/// No ambient transaction, impersonation, generic payment event, or synthesized authority.</summary>
internal sealed class OrderPromotionPostCheckoutIntegrationHandler(OrderPromotionPostCheckoutDispatcher dispatcher)
    : IIntegrationEventHandler<OrderPromotionPostCheckoutIntegrationEvent>
{
    public async Task HandleAsync(OrderPromotionPostCheckoutIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (integrationEvent is null || integrationEvent.Metadata.EventType != OrderPromotionPostCheckoutIntegrationEvent.EventTypeName
            || integrationEvent.Metadata.Version != 1 || integrationEvent.Metadata.EventId == Guid.Empty
            || await dispatcher.DispatchAsync(new(integrationEvent.ReserveOperationId, integrationEvent.IntentId,
                integrationEvent.ClaimId, integrationEvent.CheckoutId, integrationEvent.CartId), integrationEvent.TerminalOperationId,
                integrationEvent.OrderDecisionEventId ?? integrationEvent.Metadata.EventId, cancellationToken,
                integrationEvent.OrderDecisionEventId.HasValue ? integrationEvent.Metadata.EventId : null) is null)
            throw new ContractOperationException("order.promotion_terminal.unresolved");
    }
}
