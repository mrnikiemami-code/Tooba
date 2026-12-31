using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Events;

/// <summary>A durable local reservation was stored. This notification is not owner
/// authority or payment/stock confirmation; consumers must reread the exact claim.</summary>
public sealed class PromotionClaimReservedIntegrationEvent : IIntegrationEvent
{
    /// <summary>Stable outbox type.</summary>
    public const string EventTypeName = "promotion.claim.reserved.v1";

    /// <inheritdoc />
    [JsonIgnore] public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>Exact claim identity.</summary>
    public Guid ClaimId { get; init; }
    /// <summary>Canonical store/market namespace fingerprint, for scoped consistency checks.</summary>
    public string ScopeFingerprint { get; init; } = "";
    /// <summary>Exact checkout identity.</summary>
    public Guid CheckoutId { get; init; }
    /// <summary>Reserved campaign identity.</summary>
    public Guid CampaignId { get; init; }
    /// <summary>Durable claim version.</summary>
    public long ClaimVersion { get; init; }
    /// <summary>Fixed accepted expiration.</summary>
    public DateTimeOffset ExpiresAt { get; init; }
}
