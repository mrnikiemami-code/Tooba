using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Events;

/// <summary>Durable terminal claim notification. Consumers deduplicate EventId/version and
/// reread authoritative state; this is not a refund, payment or inventory command.</summary>
public sealed class PromotionClaimTerminalIntegrationEvent : IIntegrationEvent
{
    /// <summary>Stable event type for all terminal destinations.</summary>
    public const string EventTypeName = "promotion.claim.terminal.v1";

    /// <inheritdoc />
    [JsonIgnore] public EventMetadata Metadata { get; set; } = EventMetadataFactory.ForDomain(EventTypeName);

    /// <summary>Exact claim identity.</summary>
    public Guid ClaimId { get; init; }
    /// <summary>Canonical store/market namespace fingerprint, for scoped consistency checks.</summary>
    public string ScopeFingerprint { get; init; } = "";
    /// <summary>Related checkout.</summary>
    public Guid CheckoutId { get; init; }
    /// <summary>Immutable claim campaign.</summary>
    public Guid CampaignId { get; init; }
    /// <summary>Durable aggregate version.</summary>
    public long ClaimVersion { get; init; }
    /// <summary>Consumed, released or expired state.</summary>
    public string TerminalState { get; init; } = "";
    /// <summary>Known consumed Order identity, if applicable.</summary>
    public Guid? OrderId { get; init; }
    /// <summary>Fixed accepted expiration.</summary>
    public DateTimeOffset ExpiresAt { get; init; }
}
