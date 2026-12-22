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
    IReadOnlyList<string> ActivationBlockers);

/// <summary>Lifecycle transition outcome carrying the transition row identity and refreshed snapshot.</summary>
public sealed record CampaignContractTransitionResult(CampaignContractSnapshot Snapshot, Guid TransitionId);

/// <summary>Authenticated caller whose actual Party identity is resolved server-side for valuation approval.</summary>
public sealed record GiftValuationApprovalActor(Guid ActorUserId, bool SellerChannel, Guid? AuthenticatedSellerPartyId);

/// <summary>Client request to approve one pending gift valuation; authority and actor are resolved by the server.</summary>
public sealed record GiftValuationApprovalRequest(long ExpectedRevision, Guid RevisionId, Guid ValuationId,
    Guid BenefitId, string Authority, string Basis, long AmountMinor, string Currency, int? ValidityDays,
    string? AgreementRef);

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
        CampaignContractDocument document, CancellationToken token);

    /// <summary>Applies one frozen lifecycle transition and records its append-only transition row.</summary>
    Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope, long expectedRevision,
        Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId, CancellationToken token);

    /// <summary>
    /// Applies one server-authorized economic valuation approval to a pending gift row in the
    /// current draft revision, resolving authority from effective per-benefit funding and the
    /// authenticated caller's actual Party identity.
    /// </summary>
    Task<CampaignContractSnapshot> ApproveGiftValuationAsync(PromotionCampaignScope scope,
        GiftValuationApprovalActor actor, GiftValuationApprovalRequest request, CancellationToken token);

    /// <summary>
    /// Reads the frozen contract terms bound to a participation request for a campaign revision,
    /// verifying the persisted fingerprint and item scope before returning. Returns null when the
    /// campaign has no S11 contract revision (legacy containment).
    /// </summary>
    Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId, long revisionNumber,
        CancellationToken token);
}
