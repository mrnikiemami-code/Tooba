using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Events;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// One formal participation request sent to a single eligible seller for an exact campaign revision.
/// Identity is (CampaignId, CampaignRevision, SellerPartyId): a replay never duplicates a request,
/// and a materially changed revision supersedes earlier open responses without inventing new consent.
/// </summary>
public sealed class CampaignParticipationRequest : IHasDomainEvents
{
    private readonly DomainEventCollector _domainEvents = new();

    private CampaignParticipationRequest() { }

    /// <inheritdoc />
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.Events;

    /// <inheritdoc />
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>Stable request identity.</summary>
    public Guid RequestId { get; private set; }
    /// <summary>Owning commercial campaign.</summary>
    public Guid CampaignId { get; private set; }
    /// <summary>Exact campaign revision this request binds.</summary>
    public long CampaignRevision { get; private set; }
    /// <summary>Recipient seller Party, resolved server-side from the campaign item scope.</summary>
    public Guid SellerPartyId { get; private set; }
    /// <summary>Comma-separated role codes (selling, gift-supplier) the seller participates as.</summary>
    public string Roles { get; private set; } = "";
    /// <summary>Machine status: pending | accepted | declined | expired | superseded.</summary>
    public string Status { get; private set; } = CampaignParticipationStatuses.Pending;
    /// <summary>Absolute response deadline (server clock, UTC).</summary>
    public DateTimeOffset ResponseDeadline { get; private set; }
    /// <summary>Material-terms fingerprint; identical re-confirm proves a nonmaterial change.</summary>
    public string TermsFingerprint { get; private set; } = "";
    /// <summary>Campaign name snapshot for the seller letter.</summary>
    public string CampaignName { get; private set; } = "";
    /// <summary>Campaign effective start snapshot.</summary>
    public DateTimeOffset EffectiveFrom { get; private set; }
    /// <summary>Campaign effective end snapshot.</summary>
    public DateTimeOffset? EffectiveTo { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Response instant, when answered or classified.</summary>
    public DateTimeOffset? RespondedAt { get; private set; }

    /// <summary>Creates a pending request for one recipient at one campaign revision.</summary>
    public static CampaignParticipationRequest Create(Guid requestId, Guid campaignId, long campaignRevision,
        Guid sellerPartyId, IEnumerable<string> roles, DateTimeOffset responseDeadline, string termsFingerprint,
        string campaignName, DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, DateTimeOffset now)
    {
        if (requestId == Guid.Empty || campaignId == Guid.Empty || sellerPartyId == Guid.Empty
            || campaignRevision < 1 || responseDeadline <= now || responseDeadline >= effectiveFrom
            || string.IsNullOrWhiteSpace(termsFingerprint) || termsFingerprint.Length > 128
            || string.IsNullOrWhiteSpace(campaignName) || campaignName.Length > 256
            || (effectiveTo is not null && effectiveTo <= effectiveFrom))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var roleList = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim().ToLowerInvariant()).Distinct().OrderBy(r => r).ToArray();
        if (roleList.Length == 0 || roleList.Any(role => role != PromotionParticipationRoles.Selling && role != PromotionParticipationRoles.GiftSupplier))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var request = new CampaignParticipationRequest
        {
            RequestId = requestId,
            CampaignId = campaignId,
            CampaignRevision = campaignRevision,
            SellerPartyId = sellerPartyId,
            Roles = string.Join(",", roleList),
            Status = CampaignParticipationStatuses.Pending,
            ResponseDeadline = responseDeadline,
            TermsFingerprint = termsFingerprint,
            CampaignName = campaignName,
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo,
            CreatedAt = now,
        };
        request._domainEvents.Add(new CampaignParticipationRequestedDomainEvent(requestId, campaignId, campaignRevision, sellerPartyId));
        return request;
    }

    /// <summary>Whether this request may still be answered at the given server instant.</summary>
    public bool IsOpen(DateTimeOffset now) =>
        Status == CampaignParticipationStatuses.Pending && now < ResponseDeadline;

    /// <summary>Effective status, lazily classifying a due-but-unanswered request as expired.</summary>
    public string EffectiveStatus(DateTimeOffset now) =>
        Status == CampaignParticipationStatuses.Pending && now >= ResponseDeadline
            ? CampaignParticipationStatuses.Expired
            : Status;

    /// <summary>Accepts a still-open request; late or already-resolved requests are rejected.</summary>
    public void Accept(DateTimeOffset now)
    {
        if (!IsOpen(now)) throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
        Status = CampaignParticipationStatuses.Accepted;
        RespondedAt = now;
    }

    /// <summary>Declines a still-open request; late or already-resolved requests are rejected.</summary>
    public void Decline(DateTimeOffset now)
    {
        if (!IsOpen(now)) throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
        Status = CampaignParticipationStatuses.Declined;
        RespondedAt = now;
    }

    /// <summary>Supersedes any still-open request during a material revision change; leaves resolved history intact.</summary>
    public void SupersedeIfOpen(DateTimeOffset now)
    {
        if (Status == CampaignParticipationStatuses.Pending)
        {
            Status = CampaignParticipationStatuses.Superseded;
            RespondedAt = now;
        }
    }

    /// <summary>
    /// Excludes this single recipient from the confirmed revision. Only a pending or accepted request
    /// can be excluded; terminal responses keep their audit status.
    /// </summary>
    public void Exclude(DateTimeOffset now)
    {
        if (Status is not (CampaignParticipationStatuses.Pending or CampaignParticipationStatuses.Accepted))
            throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
        Status = CampaignParticipationStatuses.Excluded;
        RespondedAt = now;
    }
}

/// <summary>Stable participation role codes carried by a request and its recipient snapshot.</summary>
public static class PromotionParticipationRoles
{
    /// <summary>The seller supplies in-scope offers for the campaign.</summary>
    public const string Selling = "selling";
    /// <summary>The seller supplies gifts or gift components whose funding depends on this campaign.</summary>
    public const string GiftSupplier = "gift-supplier";
}

/// <summary>Stable participation request statuses.</summary>
public static class CampaignParticipationStatuses
{
    /// <summary>Awaiting the seller's response.</summary>
    public const string Pending = "pending";
    /// <summary>The seller accepted the exact revision.</summary>
    public const string Accepted = "accepted";
    /// <summary>The seller declined.</summary>
    public const string Declined = "declined";
    /// <summary>The deadline passed with no response.</summary>
    public const string Expired = "expired";
    /// <summary>A material terms change superseded this request.</summary>
    public const string Superseded = "superseded";
    /// <summary>The campaign owner excluded this seller from the confirmed revision.</summary>
    public const string Excluded = "excluded";
}
