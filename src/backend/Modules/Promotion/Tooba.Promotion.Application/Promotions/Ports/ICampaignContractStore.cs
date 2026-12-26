using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Authoritative S11 contract snapshot for one campaign including its latest revision.</summary>
public sealed record CampaignContractSnapshot(
    Guid CampaignId,
    Guid? SellerPartyId,
    string Name,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    long CampaignRevision,
    Guid? RevisionId,
    long RevisionNumber,
    short ContractVersion,
    string Lifecycle,
    string? Market,
    string? Currency,
    DateTimeOffset? ParticipationDeadline,
    string? TermsFingerprint,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? EndedAt,
    DateTimeOffset? WithdrawnAt,
    DateTimeOffset? SupersededAt,
    CampaignContractDocument? Document,
    IReadOnlyList<string> PublishBlockers,
    IReadOnlyList<string> ActivationBlockers,
    IReadOnlyDictionary<string, string>? LocalizedNames = null,
    string? Description = null,
    bool CombinableWithCampaigns = false,
    IReadOnlyList<CampaignGiftCommitmentView>? GiftCommitments = null,
    bool AllowSellerGiftReplacement = false);

/// <summary>Read-only immutable financial basis from the exact persisted revision; minor units use
/// decimal strings to preserve all 64-bit integer values across browser JSON.</summary>
public sealed record CampaignGiftCommitmentView(Guid CommitmentId, Guid RevisionId, Guid BenefitId,
    Guid? GiftItemId, Guid? TierGiftId, string RowKind, Guid ReferenceOfferId, Guid? BundleId,
    long? BundleRevision, decimal Quantity, Guid SupplierPartyId, string Authority, Guid PlanId,
    string Market, string Currency, int CurrencyDecimalPlaces, int SalesChannel, Guid PriceId, string UnitPriceMinor,
    string TotalMinor, string CustomerChargeMinor, DateTimeOffset CommittedAt,
    IReadOnlyList<CampaignGiftCommitmentShareView> Shares);

/// <summary>Frozen committed funding share (not calculated from current funding intent).</summary>
public sealed record CampaignGiftCommitmentShareView(Guid AllocationId, string PartyType, Guid? PartyId,
    int ShareBps, string ShareAmountMinor);

/// <summary>Authoring profile fields persisted with the campaign contract revision header.</summary>
public sealed record CampaignContractProfile(IReadOnlyDictionary<string, string>? Names,
    string? Description, bool CombinableWithCampaigns, bool AllowSellerGiftReplacement = false);

/// <summary>Lifecycle transition outcome carrying the transition row identity and refreshed snapshot.</summary>
public sealed record CampaignContractTransitionResult(CampaignContractSnapshot Snapshot, Guid TransitionId);

/// <summary>
/// Server-revalidated quote for replacing one seller gift row in the current confirmed revision.
/// Both sides are frozen economic snapshots; nothing is persisted and no inventory is reserved.
/// </summary>
public sealed record CampaignGiftReplacementQuote(
    Guid CampaignId, long CampaignRevision, Guid RevisionId, string RevisionTermsFingerprint,
    DateTimeOffset ResponseDeadline, Guid SellerPartyId,
    GiftReplacementSideTerms Original, GiftReplacementSideTerms Proposed,
    string OriginalTermsFingerprint, string ProposedTermsFingerprint,
    string OriginalTermsJson, string ProposedTermsJson);

/// <summary>Store seam for the S11 frozen campaign contract aggregate.</summary>
public interface ICampaignContractStore
{
    /// <summary>Reads the latest or explicitly requested exact historical revision within the authorized campaign.</summary>
    Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token, Guid? revisionId = null);

    /// <summary>
    /// Saves a complete draft document. An existing draft is rewritten in place; a non-draft latest
    /// revision is superseded and a new revision number opens as draft.
    /// </summary>
    Task<CampaignContractSnapshot> SaveDraftAsync(PromotionCampaignScope scope, long expectedRevision,
        string name, DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, string? market,
        CampaignContractDocument document, CancellationToken token, CampaignContractProfile? profile = null);

    /// <summary>Applies one frozen lifecycle transition and records its append-only transition row.</summary>
    Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope, long expectedRevision,
        Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId, CancellationToken token);

    /// <summary>
    /// Reads the frozen contract terms bound to a participation request for a campaign revision,
    /// verifying the persisted fingerprint and item scope before returning. Returns null when the
    /// campaign has no S11 contract revision (legacy containment).
    /// </summary>
    Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId, long revisionNumber,
        CancellationToken token);

    /// <summary>Checks current live scope and fingerprint, never snapshot-only response authority.</summary>
    Task<CampaignParticipationTerms?> GetCurrentParticipationTermsAsync(Guid campaignId, long revisionNumber,
        CancellationToken token);

    /// <summary>
    /// Revalidates the current confirmed contract and owner references for replacing exactly one of
    /// the seller's gift rows with that seller's own eligible Offer or Bundle. Never writes anything.
    /// </summary>
    Task<CampaignGiftReplacementQuote> QuoteGiftReplacementAsync(Guid campaignId, long revisionNumber,
        Guid sellerPartyId, Guid giftRowId, string proposedRowKind, Guid proposedReferenceOfferId,
        Guid? proposedBundleId, long? proposedBundleRevision, CancellationToken token);
}
