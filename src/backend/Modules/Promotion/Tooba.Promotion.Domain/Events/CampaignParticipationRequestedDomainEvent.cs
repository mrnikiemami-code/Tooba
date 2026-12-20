using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Domain.Events;

/// <summary>
/// One formal participation request was durably created for a seller at a confirmed campaign revision.
/// Raised inside the same transaction as the request row so the outbox and the in-app letter stay atomic.
/// </summary>
public sealed class CampaignParticipationRequestedDomainEvent : IDomainEvent
{
    /// <summary>Stable event name.</summary>
    public const string EventTypeName = "promotion.participation.requested.v1";

    /// <summary>Creates the event for one recipient.</summary>
    public CampaignParticipationRequestedDomainEvent(Guid requestId, Guid campaignId, long campaignRevision, Guid sellerPartyId)
    {
        RequestId = requestId;
        CampaignId = campaignId;
        CampaignRevision = campaignRevision;
        SellerPartyId = sellerPartyId;
        Metadata = EventMetadataFactory.ForDomain(EventTypeName);
    }

    /// <inheritdoc />
    public EventMetadata Metadata { get; }

    /// <summary>The durable request/letter identity.</summary>
    public Guid RequestId { get; }
    /// <summary>Owning campaign.</summary>
    public Guid CampaignId { get; }
    /// <summary>Exact confirmed campaign revision.</summary>
    public long CampaignRevision { get; }
    /// <summary>Recipient seller Party.</summary>
    public Guid SellerPartyId { get; }
}
