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
    bool CombinableWithCampaigns = false);

/// <summary>Authoring profile fields persisted with the campaign contract revision header.</summary>
public sealed record CampaignContractProfile(IReadOnlyDictionary<string, string>? Names,
    string? Description, bool CombinableWithCampaigns);

/// <summary>Lifecycle transition outcome carrying the transition row identity and refreshed snapshot.</summary>
public sealed record CampaignContractTransitionResult(CampaignContractSnapshot Snapshot, Guid TransitionId);

/// <summary>Store seam for the S11 frozen campaign contract aggregate.</summary>
public interface ICampaignContractStore
{
    /// <summary>Reads the latest contract revision and its material terms for one campaign.</summary>
    Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token);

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
}
