namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// Confirm request: the caller supplies the authored item scope and material deadline. The store
/// authoritatively resolves the exact recipient set from that scope (never a browser-supplied list) and
/// transacts the campaign confirmation with one durable participation request per distinct recipient.
/// </summary>
public sealed record ConfirmPromotionCampaignRequest(
    PromotionCampaignScope Scope, long ExpectedRevision, DateTimeOffset ResponseDeadline,
    PromotionItemScopeSpec ScopeSpec, string Currency, string Locale, string TermsFingerprint);

/// <summary>Outcome of a confirmation: the confirmed revision, distinct recipient count and whether it replayed.</summary>
public sealed record ConfirmPromotionCampaignReceipt(
    long ConfirmedRevision, DateTimeOffset ResponseDeadline, int RecipientCount, bool Replayed);

/// <summary>Current confirmed revision totals; Superseded is a separate historical count and is not part of TotalRecipients.</summary>
public sealed record CampaignParticipationSummary(
    Guid CampaignId, string Status, long? ConfirmedRevision, DateTimeOffset? ResponseDeadline,
    int TotalRecipients, int Pending, int Accepted, int Declined, int Expired, int Superseded);

/// <summary>One seller inbox row for the authenticated recipient.</summary>
public sealed record SellerParticipationInboxRow(
    Guid RequestId, Guid CampaignId, string CampaignName, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, DateTimeOffset ResponseDeadline, string Status, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, DateTimeOffset? RespondedAt);

/// <summary>Bounded seller inbox page with an unread/new count.</summary>
public sealed record SellerParticipationInboxPage(
    IReadOnlyList<SellerParticipationInboxRow> Rows, int TotalCount, int Page, int PageSize);

/// <summary>Persisted participation letter metadata. Economic terms are not persisted by the current authoring schema; CanAccept fails closed.</summary>
public sealed record SellerParticipationLetter(
    Guid RequestId, Guid CampaignId, string CampaignName, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, DateTimeOffset ResponseDeadline, string Status, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, DateTimeOffset? RespondedAt, bool CanRespond, bool CanAccept = false);

/// <summary>Owning-module port for the campaign confirmation lifecycle and durable seller letters.</summary>
public interface ICampaignParticipationStore
{
    /// <summary>Confirms the campaign transactionally and produces one durable letter per distinct recipient.</summary>
    Task<ConfirmPromotionCampaignReceipt> ConfirmAsync(ConfirmPromotionCampaignRequest request, CancellationToken token);

    /// <summary>Admin monitoring snapshot; null-safe for a not-yet-confirmed campaign.</summary>
    Task<CampaignParticipationSummary> GetSummaryAsync(PromotionCampaignScope scope, CancellationToken token);

    /// <summary>Paged participation inbox for the authenticated seller only.</summary>
    Task<SellerParticipationInboxPage> ListForSellerAsync(Guid sellerPartyId, string? statusFilter, int page,
        int pageSize, CancellationToken token);

    /// <summary>One letter for the authenticated seller only; a foreign request id is not-found.</summary>
    Task<SellerParticipationLetter> GetLetterAsync(Guid sellerPartyId, Guid requestId, CancellationToken token);

    /// <summary>Accept or decline a still-open letter owned by the authenticated seller.</summary>
    Task<SellerParticipationLetter> RespondAsync(Guid sellerPartyId, Guid requestId, bool accept, CancellationToken token);
}
