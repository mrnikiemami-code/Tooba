using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Events;
using Tooba.Promotion.Domain.Merchandising;

namespace Tooba.Promotion.Infrastructure.Events;

/// <summary>
/// One formal seller participation request was durably created for a confirmed campaign revision.
/// </summary>
public sealed class CampaignParticipationRequestedIntegrationEvent : IIntegrationEvent
{
    /// <summary>
    /// Stable event name.
    /// </summary>
    public const string EventTypeName = "promotion.participation.requested.v1";

    /// <inheritdoc />
    [System.Text.Json.Serialization.JsonIgnore]
    /// <summary>Promotion public member.</summary>
    public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>Durable request/letter identity.</summary>
    public Guid RequestId { get; set; }
    /// <summary>Owning campaign.</summary>
    public Guid CampaignId { get; set; }
    /// <summary>Exact confirmed campaign revision.</summary>
    public long CampaignRevision { get; set; }
    /// <summary>Recipient seller Party.</summary>
    public Guid SellerPartyId { get; set; }
}

/// <summary>
/// ایجاد پروموشن.
/// </summary>
public sealed class PromotionCreatedIntegrationEvent : IIntegrationEvent
{
    /// <summary>
    /// نام پایدار.
    /// </summary>
    public const string EventTypeName = "promotion.created.v1";

    /// <inheritdoc />
    [System.Text.Json.Serialization.JsonIgnore]
/// <summary>Promotion public member.</summary>
    public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>
    /// پروموشن.
    /// </summary>
    public Guid PromotionId { get; set; }
}

/// <summary>
/// فعال‌سازی پروموشن.
/// </summary>
public sealed class PromotionActivatedIntegrationEvent : IIntegrationEvent
{
    /// <summary>
    /// نام پایدار.
    /// </summary>
    public const string EventTypeName = "promotion.activated.v1";

    /// <inheritdoc />
    [System.Text.Json.Serialization.JsonIgnore]
/// <summary>Promotion public member.</summary>
    public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>
    /// پروموشن.
    /// </summary>
    public Guid PromotionId { get; set; }
}

/// <summary>
/// تغییر تعریف.
/// </summary>
public sealed class PromotionChangedIntegrationEvent : IIntegrationEvent
{
    /// <summary>
    /// نام پایدار.
    /// </summary>
    public const string EventTypeName = "promotion.changed.v1";

    /// <inheritdoc />
    [System.Text.Json.Serialization.JsonIgnore]
/// <summary>Promotion public member.</summary>
    public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>
    /// پروموشن.
    /// </summary>
    public Guid PromotionId { get; set; }
}

/// <summary>
/// انقضای پروموشن.
/// </summary>
public sealed class PromotionExpiredIntegrationEvent : IIntegrationEvent
{
    /// <summary>
    /// نام پایدار.
    /// </summary>
    public const string EventTypeName = "promotion.expired.v1";

    /// <inheritdoc />
    [System.Text.Json.Serialization.JsonIgnore]
/// <summary>Promotion public member.</summary>
    public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>
    /// پروموشن.
    /// </summary>
    public Guid PromotionId { get; set; }
}
