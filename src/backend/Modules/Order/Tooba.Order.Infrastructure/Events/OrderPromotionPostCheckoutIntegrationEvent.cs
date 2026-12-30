using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;

namespace Tooba.Order.Infrastructure.Events;

/// <summary>Internal Order outbox notification of the exact durably recorded V2 final decision.
/// Payload identities select a primary row; they are not authorization or economic facts.</summary>
public sealed class OrderPromotionPostCheckoutIntegrationEvent : IIntegrationEvent
{
    public const string EventTypeName = "order.promotion_post_checkout_decided.v1";

    [JsonIgnore] public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    public Guid ReserveOperationId { get; init; }
    public Guid IntentId { get; init; }
    public Guid ClaimId { get; init; }
    public Guid CheckoutId { get; init; }
    public Guid CartId { get; init; }
    public Guid TerminalOperationId { get; init; }
    // Null on original decision. Compensation re-notifies the same command with its own event ID.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OrderDecisionEventId { get; init; }
}
