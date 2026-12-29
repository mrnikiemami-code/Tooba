using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Events;

/// <summary>Immutable economic publication or admission state changed. Consumers must re-read the
/// authoritative state; the event itself grants no checkout capability.</summary>
public sealed class CampaignEconomicStateChangedIntegrationEvent : IIntegrationEvent
{
    /// <summary>Stable outbox type.</summary>
    public const string EventTypeName = "promotion.economic-state.changed.v1";

    /// <inheritdoc />
    [JsonIgnore] public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>Durable campaign identity.</summary>
    public Guid CampaignId { get; init; }
    /// <summary>Immutable publication identity.</summary>
    public Guid RevisionId { get; init; }
    /// <summary>New execution epoch.</summary>
    public long Epoch { get; init; }
    /// <summary>Whether admission was open at this event (must be revalidated).</summary>
    public bool AdmissionOpen { get; init; }
}
