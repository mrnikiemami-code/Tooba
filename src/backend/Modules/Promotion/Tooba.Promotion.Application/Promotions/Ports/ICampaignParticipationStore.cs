using Tooba.Promotion.Domain.ValueObjects;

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
    int TotalRecipients, int Pending, int Accepted, int Declined, int Expired, int Superseded,
    int Excluded = 0, int PendingGiftReplacements = 0, int ApprovedGiftReplacements = 0);

/// <summary>One confirmed recipient, with current persisted response and optional Party display name.</summary>
public sealed record CampaignParticipationRosterRow(Guid SellerPartyId, string? DisplayName,
    IReadOnlyList<string> Roles, string Status, bool CanExclude,
    bool AllowSellerGiftReplacement = false,
    SellerGiftReplacementProposalView? PendingGiftReplacement = null,
    IReadOnlyList<SellerGiftReplacementProposalView>? GiftReplacementHistory = null,
    CampaignGiftReplacementAgreementView? EffectiveGiftReplacement = null,
    Guid RequestId = default);

/// <summary>Exactly one current confirmed revision; history is not included in the roster totals.</summary>
public sealed record CampaignParticipationRosterPage(Guid CampaignId, long ConfirmedRevision, int Page,
    int PageSize, int TotalCount, IReadOnlyList<CampaignParticipationRosterRow> Rows);

/// <summary>One persisted item-scope reference group bound to the frozen contract revision.</summary>
public sealed record CampaignParticipationScopeReference(Guid SelectionSetId, Guid NodeId, long SetRevision, int MemberCount);

/// <summary>Bounded inline preview (only for small scopes), plus exact per-node snapshot identities.</summary>
public sealed record CampaignParticipationScopeGroup(string Kind, IReadOnlyList<Guid> Ids,
    IReadOnlyList<CampaignParticipationScopeReference>? Selections = null);

/// <summary>One page of authored scope members of the exact seller-letter revision.</summary>
public sealed record SellerParticipationScopePage(Guid RevisionId, string TermsFingerprint, string Kind,
    Guid SelectionSetId, long SetRevision, int MemberCount, int Page, int PageSize, IReadOnlyList<Guid> Ids, IReadOnlyList<Guid>? SellerRelevantIds = null);

/// <summary>Readable condition tree node exposed to sellers so inclusion/exclusion logic is explicit.</summary>
public sealed record CampaignParticipationConditionNode(
    string Kind, string? Operator, bool Excluding, string? Fact, bool IncludeDescendants,
    int MemberCount, IReadOnlyList<CampaignParticipationConditionNode> Children,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    PromotionProductQuantityOperands? ProductQuantities = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    PromotionSalePriceTerm? SalePrice = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    PromotionBundleRevisionOperands? BundleRevisions = null);

/// <summary>Campaign scope mode for sellers: "all_items" or a persisted condition tree.</summary>
public sealed record CampaignParticipationConditionSummary(
    string Mode, CampaignParticipationConditionNode? Root,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, IReadOnlyDictionary<Guid, string>>? ProductLabels = null);

/// <summary>
/// Complete immutable economic terms of the frozen S11 contract revision bound to a participation
/// request: header, persisted item scope, benefits (incl. tiers/gifts/caps), funding and limits.
/// </summary>
public sealed record CampaignParticipationTerms(
    Guid RevisionId, long RevisionNumber, string Lifecycle, string Currency, string? Market,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, DateTimeOffset? ParticipationDeadline,
    string TermsFingerprint, CampaignContractDocument Document,
    IReadOnlyList<CampaignParticipationScopeGroup> ItemScope,
    CampaignParticipationConditionSummary Conditions, string? ConditionSemanticFingerprint = null,
    string? SemanticTermsFingerprint = null, int? CurrencyDecimalPlaces = null,
    bool AllowSellerGiftReplacement = false);

/// <summary>One seller inbox row for the authenticated recipient.</summary>
public sealed record SellerParticipationInboxRow(
    Guid RequestId, Guid CampaignId, string CampaignName, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, DateTimeOffset ResponseDeadline, string Status, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, DateTimeOffset? RespondedAt);

/// <summary>Bounded seller inbox page with an unread/new count.</summary>
public sealed record SellerParticipationInboxPage(
    IReadOnlyList<SellerParticipationInboxRow> Rows, int TotalCount, int Page, int PageSize);

/// <summary>One seller-owned frozen gift row eligible for replacement in the current letter.</summary>
public sealed record SellerGiftReplacementRow(
    Guid GiftRowId, Guid BenefitId, Guid? TierId, string RowKind, Guid ReferenceOfferId,
    Guid? BundleId, long? BundleRevision, decimal Quantity);

/// <summary>Server-revalidated comparison quote for one proposed seller gift replacement.</summary>
public sealed record SellerGiftReplacementQuoteView(
    Guid RequestId, Guid CampaignId, long CampaignRevision, Guid RevisionId,
    string RevisionTermsFingerprint, DateTimeOffset ResponseDeadline, Guid SellerPartyId,
    Guid GiftRowId, Guid BenefitId, Guid? TierId,
    GiftReplacementSideTerms Original, GiftReplacementSideTerms Proposed,
    string OriginalTermsFingerprint, string ProposedTermsFingerprint, string TermsFingerprint);

/// <summary>Explicit seller agreement to the exact displayed replacement terms.</summary>
public sealed record GiftReplacementSubmission(
    Guid GiftRowId, string ProposedRowKind, Guid ProposedReferenceOfferId,
    Guid? ProposedBundleId, long? ProposedBundleRevision,
    string OriginalTermsFingerprint, string ProposedTermsFingerprint, string TermsFingerprint);

/// <summary>One durable proposal version with both frozen displayed sides.</summary>
public sealed record SellerGiftReplacementProposalView(
    Guid ProposalId, Guid RequestId, Guid CampaignId, long CampaignRevision, Guid RevisionId,
    int ProposalVersion, string Status, string TermsFingerprint,
    string OriginalTermsFingerprint, string ProposedTermsFingerprint,
    Guid BenefitId, Guid? TierId, Guid GiftRowId,
    string OriginalRowKind, Guid OriginalReferenceOfferId, Guid? OriginalBundleId, long? OriginalBundleRevision,
    string ProposedRowKind, Guid ProposedReferenceOfferId, Guid? ProposedBundleId, long? ProposedBundleRevision,
    decimal Quantity, string Authority, Guid PlanId, string Market, string Currency, int CurrencyDecimalPlaces,
    int SalesChannel, Guid ProposedPriceId, long ProposedUnitPriceMinor, long ProposedTotalMinor,
    long CustomerChargeMinor, GiftReplacementSideTerms? Original, GiftReplacementSideTerms? Proposed,
    DateTimeOffset ResponseDeadline, Guid SubmittedByPartyId, DateTimeOffset SubmittedAt,
    Guid? DecidedByActorId, DateTimeOffset? DecidedAt);

/// <summary>Append-only approved seller-specific replacement agreement.</summary>
public sealed record CampaignGiftReplacementAgreementView(
    Guid AgreementId, Guid ProposalId, Guid RequestId, Guid CampaignId, long CampaignRevision,
    Guid RevisionId, string TermsFingerprint, Guid SellerPartyId, int ProposalVersion,
    Guid BenefitId, Guid? TierId, Guid GiftRowId, GiftReplacementSideTerms? Original,
    GiftReplacementSideTerms? Proposed, Guid ApprovedByActorId, DateTimeOffset ApprovedAt);

/// <summary>Receipt for an admin approval or rejection decision bound to one exact proposal version.</summary>
public sealed record CampaignGiftReplacementDecisionReceipt(
    Guid CampaignId, long CampaignRevision, Guid RequestId, Guid SellerPartyId,
    Guid ProposalId, int ProposalVersion, string ProposalStatus, string RequestStatus,
    string TermsFingerprint, string OriginalTermsFingerprint, string ProposedTermsFingerprint,
    CampaignGiftReplacementAgreementView? Agreement = null);

/// <summary>Persisted participation letter metadata plus the frozen contract terms when bound.</summary>
public sealed record SellerParticipationLetter(
    Guid RequestId, Guid CampaignId, string CampaignName, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, DateTimeOffset ResponseDeadline, string Status, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, DateTimeOffset? RespondedAt, bool CanRespond, bool CanAccept = false,
    CampaignParticipationTerms? Terms = null, bool TermsStale = false,
    bool AllowSellerGiftReplacement = false, bool CanProposeGiftReplacement = false,
    IReadOnlyList<SellerGiftReplacementRow>? ReplaceableGiftRows = null,
    SellerGiftReplacementProposalView? PendingGiftReplacement = null,
    IReadOnlyList<SellerGiftReplacementProposalView>? GiftReplacementHistory = null,
    CampaignGiftReplacementAgreementView? EffectiveGiftReplacement = null);

/// <summary>Receipt for excluding one seller from a confirmed campaign revision.</summary>
public sealed record SellerParticipationExclusionReceipt(
    Guid CampaignId, long CampaignRevision, Guid SellerPartyId, string Status);

/// <summary>Owning-module port for the campaign confirmation lifecycle and durable seller letters.</summary>
public interface ICampaignParticipationStore
{
    /// <summary>Confirms the campaign transactionally and produces one durable letter per distinct recipient.</summary>
    Task<ConfirmPromotionCampaignReceipt> ConfirmAsync(ConfirmPromotionCampaignRequest request, CancellationToken token);

    /// <summary>Admin monitoring snapshot; null-safe for a not-yet-confirmed campaign.</summary>
    Task<CampaignParticipationSummary> GetSummaryAsync(PromotionCampaignScope scope, CancellationToken token);

    /// <summary>Current revision's persisted recipients, optionally restricted by a bounded Party search.</summary>
    Task<CampaignParticipationRosterPage> GetRosterAsync(PromotionCampaignScope scope, long revision, int page,
        IReadOnlyCollection<Guid>? matchingSellerIds, CancellationToken token);

    /// <summary>Paged participation inbox for the authenticated seller only.</summary>
    Task<SellerParticipationInboxPage> ListForSellerAsync(Guid sellerPartyId, string? statusFilter, int page,
        int pageSize, CancellationToken token);

    /// <summary>One letter for the authenticated seller only; a foreign request id is not-found.</summary>
    Task<SellerParticipationLetter> GetLetterAsync(Guid sellerPartyId, Guid requestId, CancellationToken token);

    /// <summary>Read an exact, bounded authored selection page through the authenticated recipient's letter.</summary>
    Task<SellerParticipationScopePage> ReadScopePageAsync(Guid sellerPartyId, Guid requestId, Guid revisionId,
        string termsFingerprint, string kind, Guid selectionSetId, long setRevision, int memberCount, int page,
        CancellationToken token);

    /// <summary>Accept or decline a still-open letter owned by the authenticated seller.</summary>
    Task<SellerParticipationLetter> RespondAsync(Guid sellerPartyId, Guid requestId, bool accept, CancellationToken token);

    /// <summary>Excludes exactly one seller recipient from the currently confirmed campaign revision.</summary>
    Task<SellerParticipationExclusionReceipt> ExcludeAsync(PromotionCampaignScope scope, long campaignRevision,
        Guid sellerPartyId, CancellationToken token);

    /// <summary>Revalidates and quotes one replacement of this seller's gift row without writing anything.</summary>
    Task<SellerGiftReplacementQuoteView> QuoteGiftReplacementAsync(Guid sellerPartyId, Guid requestId,
        Guid giftRowId, string proposedRowKind, Guid proposedReferenceOfferId, Guid? proposedBundleId,
        long? proposedBundleRevision, CancellationToken token);

    /// <summary>Submits one seller proposal agreeing to the exact displayed replacement terms.</summary>
    Task<SellerParticipationLetter> SubmitGiftReplacementAsync(Guid sellerPartyId, Guid requestId,
        GiftReplacementSubmission submission, CancellationToken token);

    /// <summary>Withdraws the seller's still-pending proposal bound to its exact version.</summary>
    Task<SellerParticipationLetter> WithdrawGiftReplacementAsync(Guid sellerPartyId, Guid requestId,
        Guid proposalId, int proposalVersion, CancellationToken token);

    /// <summary>Approves one exact pending proposal version, finalizing participation atomically.</summary>
    Task<CampaignGiftReplacementDecisionReceipt> ApproveGiftReplacementAsync(CampaignCustomerEditScope scope,
        Guid requestId, Guid proposalId, int proposalVersion, string termsFingerprint, CancellationToken token);

    /// <summary>Rejects one exact pending proposal version, keeping the letter unanswered on original terms.</summary>
    Task<CampaignGiftReplacementDecisionReceipt> RejectGiftReplacementAsync(CampaignCustomerEditScope scope,
        Guid requestId, Guid proposalId, int proposalVersion, string termsFingerprint, CancellationToken token);
}
