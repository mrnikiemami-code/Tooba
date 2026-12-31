using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;

namespace Tooba.Order.Infrastructure.Events;

/// <summary>Internal Order outbox notification of the exact durably recorded V2 final decision.
/// Payload identities select a primary row; they are not authorization or economic facts.</summary>
public sealed class OrderPromotionPostCheckoutIntegrationEvent : IIntegrationEvent
{
    /// <summary>شناسه پایدار نوع رخداد Outbox.</summary>
    public const string EventTypeName = "order.promotion_post_checkout_decided.v1";

    /// <inheritdoc />
    [JsonIgnore] public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>شناسه عملیات اولیه رزرو.</summary>
    public Guid ReserveOperationId { get; init; }
    /// <summary>شناسه تغییرناپذیر intent پذیرفته‌شده.</summary>
    public Guid IntentId { get; init; }
    /// <summary>شناسه تعهد مرتبط پروموشن.</summary>
    public Guid ClaimId { get; init; }
    /// <summary>شناسه Checkout مالک.</summary>
    public Guid CheckoutId { get; init; }
    /// <summary>شناسه سبد در همان دامنه مالک.</summary>
    public Guid CartId { get; init; }
    /// <summary>شناسه عملیات نهایی تعهد.</summary>
    public Guid TerminalOperationId { get; init; }
    // Null on original decision. Compensation re-notifies the same command with its own event ID.
    /// <summary>شناسه رخداد تصمیم یا جبران مستقل مالک در اعلان.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OrderDecisionEventId { get; init; }
}
