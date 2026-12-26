using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Immutable S11 campaign contract revision header persisted in promotion.campaign_contract_revisions.
/// Draft revisions are mutable; non-draft material fields and child rows are protected by database triggers.
/// </summary>
public sealed class CampaignContractRevision
{
    private CampaignContractRevision() { }

    /// <summary>Stable revision identity.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning commercial campaign.</summary>
    public Guid CampaignId { get; private set; }
    /// <summary>Monotonic revision number within the campaign, starting at 1.</summary>
    public long RevisionNumber { get; private set; }
    /// <summary>Frozen contract version (currently 1).</summary>
    public short ContractVersion { get; private set; }
    /// <summary>Lifecycle state: draft | confirmed | published | active | expired | withdrawn | superseded.</summary>
    public string Lifecycle { get; private set; } = "draft";
    /// <summary>Material campaign name snapshot.</summary>
    public string Name { get; private set; } = "";
    /// <summary>Localized campaign names keyed by registry language id, canonical JSON object.</summary>
    public string? LocalizedNamesJson { get; private set; }
    /// <summary>Optional campaign description.</summary>
    public string? Description { get; private set; }
    /// <summary>Whether this campaign may combine with other campaigns.</summary>
    public bool CombinableWithCampaigns { get; private set; }
    /// <summary>Whether eligible suppliers may propose an alternative gift in their participation letter.</summary>
    public bool AllowSellerGiftReplacement { get; private set; }
    /// <summary>Seller owner when the campaign is seller-owned; null for platform/standalone.</summary>
    public Guid? SellerPartyId { get; private set; }
    /// <summary>Explicit market scope.</summary>
    public string? Market { get; private set; }
    /// <summary>ISO 4217 campaign currency; sole currency source for money columns.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Effective window start (UTC).</summary>
    public DateTimeOffset EffectiveFrom { get; private set; }
    /// <summary>Optional effective window end (UTC).</summary>
    public DateTimeOffset? EffectiveTo { get; private set; }
    /// <summary>Seller response deadline; strictly before the effective window.</summary>
    public DateTimeOffset? ParticipationDeadline { get; private set; }
    /// <summary>Lowercase SHA-256 hex of canonical material terms.</summary>
    public string TermsFingerprint { get; private set; } = "";
    /// <summary>Confirmation instant.</summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }
    /// <summary>Publication instant.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }
    /// <summary>Activation instant.</summary>
    public DateTimeOffset? ActivatedAt { get; private set; }
    /// <summary>End instant.</summary>
    public DateTimeOffset? EndedAt { get; private set; }
    /// <summary>Supersession instant.</summary>
    public DateTimeOffset? SupersededAt { get; private set; }
    /// <summary>Withdrawal instant.</summary>
    public DateTimeOffset? WithdrawnAt { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Whether this revision is still mutable by authoring commands.</summary>
    public bool IsDraft => Lifecycle == CampaignContractLifecycles.Draft;

    /// <summary>Creates a new draft revision with canonical material header values.</summary>
    public static CampaignContractRevision CreateDraft(Guid revisionId, Guid campaignId, long revisionNumber,
        string name, Guid? sellerPartyId, string? market, string currency, DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo, DateTimeOffset? participationDeadline, string termsFingerprint,
        DateTimeOffset now)
    {
        var trimmed = (name ?? "").Trim();
        var ccy = (currency ?? "").Trim().ToUpperInvariant();
        if (revisionId == Guid.Empty || campaignId == Guid.Empty || revisionNumber < 1 || sellerPartyId == Guid.Empty
            || trimmed.Length is 0 or > 256
            || (market is not null && (market.Length is 0 or > 16 || market != market.Trim()))
            || ccy.Length != 3 || ccy.Any(c => c is < 'A' or > 'Z')
            || (effectiveTo is not null && effectiveTo <= effectiveFrom)
            || (participationDeadline is not null && participationDeadline >= effectiveFrom)
            || !IsFingerprint(termsFingerprint))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignContractRevision
        {
            RevisionId = revisionId, CampaignId = campaignId, RevisionNumber = revisionNumber, ContractVersion = 1,
            Lifecycle = CampaignContractLifecycles.Draft, Name = trimmed, SellerPartyId = sellerPartyId,
            Market = market, Currency = ccy, EffectiveFrom = effectiveFrom, EffectiveTo = effectiveTo,
            ParticipationDeadline = participationDeadline, TermsFingerprint = termsFingerprint,
            CreatedAt = now, UpdatedAt = now,
        };
    }

    /// <summary>Rewrites material fields while the revision is still draft.</summary>
    public void UpdateDraft(string name, string? market, string currency, DateTimeOffset effectiveFrom,
        DateTimeOffset? effectiveTo, DateTimeOffset? participationDeadline, string termsFingerprint,
        DateTimeOffset now)
    {
        var trimmed = (name ?? "").Trim();
        var ccy = (currency ?? "").Trim().ToUpperInvariant();
        if (Lifecycle != CampaignContractLifecycles.Draft || trimmed.Length is 0 or > 256
            || ccy.Length != 3 || ccy.Any(c => c is < 'A' or > 'Z')
            || (market is not null && (market.Length is 0 or > 16 || market != market.Trim()))
            || (effectiveTo is not null && effectiveTo <= effectiveFrom)
            || (participationDeadline is not null && participationDeadline >= effectiveFrom)
            || !IsFingerprint(termsFingerprint))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        Name = trimmed; Market = market; Currency = ccy; EffectiveFrom = effectiveFrom; EffectiveTo = effectiveTo;
        ParticipationDeadline = participationDeadline; TermsFingerprint = termsFingerprint; UpdatedAt = now;
    }

    /// <summary>Rewrites presentation profile fields while the revision is still draft.</summary>
    public void UpdateProfile(string? localizedNamesJson, string? description, bool combinableWithCampaigns,
        DateTimeOffset now, bool allowSellerGiftReplacement = false)
    {
        var trimmedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (Lifecycle != CampaignContractLifecycles.Draft
            || (trimmedDescription is { Length: > 2000 })
            || (localizedNamesJson is not null && localizedNamesJson.Length > 16384))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        LocalizedNamesJson = localizedNamesJson;
        Description = trimmedDescription;
        CombinableWithCampaigns = combinableWithCampaigns;
        AllowSellerGiftReplacement = allowSellerGiftReplacement;
        UpdatedAt = now;
    }

    /// <summary>Refreshes the material-terms fingerprint after a server-side draft mutation.</summary>
    public void RefreshDraftFingerprint(string termsFingerprint, DateTimeOffset now)
    {
        if (Lifecycle != CampaignContractLifecycles.Draft || !IsFingerprint(termsFingerprint))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        TermsFingerprint = termsFingerprint;
        UpdatedAt = now;
    }

    /// <summary>Applies one frozen lifecycle transition and stamps the matching instant.</summary>
    public void TransitionTo(string next, DateTimeOffset now)
    {
        if (!CampaignContractLifecycles.IsAllowedTransition(Lifecycle, next))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        Lifecycle = next;
        switch (next)
        {
            case CampaignContractLifecycles.Confirmed: ConfirmedAt = now; break;
            case CampaignContractLifecycles.Published: PublishedAt = now; break;
            case CampaignContractLifecycles.Active: ActivatedAt = now; break;
            case CampaignContractLifecycles.Expired: EndedAt = now; break;
            case CampaignContractLifecycles.Withdrawn: WithdrawnAt = now; break;
            case CampaignContractLifecycles.Superseded: SupersededAt = now; break;
        }
        UpdatedAt = now;
    }

    internal static bool IsFingerprint(string? value) =>
        value is { Length: 64 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

/// <summary>Append-only lifecycle transition audit row persisted in promotion.campaign_contract_transitions.</summary>
public sealed class CampaignContractTransition
{
    private CampaignContractTransition() { }

    /// <summary>Stable transition identity.</summary>
    public Guid TransitionId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Previous lifecycle state; null for creation.</summary>
    public string? FromStatus { get; private set; }
    /// <summary>New lifecycle state.</summary>
    public string ToStatus { get; private set; } = "";
    /// <summary>Acting party identity when known.</summary>
    public Guid? ActorPartyId { get; private set; }
    /// <summary>Optional transition reason.</summary>
    public string? Reason { get; private set; }
    /// <summary>Transition instant (UTC).</summary>
    public DateTimeOffset OccurredAt { get; private set; }
    /// <summary>Material-terms fingerprint at transition time.</summary>
    public string? TermsFingerprint { get; private set; }

    /// <summary>Creates one append-only transition audit row.</summary>
    public static CampaignContractTransition Create(Guid transitionId, Guid revisionId, string? fromStatus,
        string toStatus, Guid? actorPartyId, string? reason, DateTimeOffset occurredAt, string? termsFingerprint)
    {
        if (transitionId == Guid.Empty || revisionId == Guid.Empty
            || (fromStatus is not null && !CampaignContractLifecycles.All.Contains(fromStatus))
            || !CampaignContractLifecycles.All.Contains(toStatus)
            || actorPartyId == Guid.Empty
            || (termsFingerprint is not null && !CampaignContractRevision.IsFingerprint(termsFingerprint)))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > 256 })
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignContractTransition
        {
            TransitionId = transitionId, RevisionId = revisionId, FromStatus = fromStatus, ToStatus = toStatus,
            ActorPartyId = actorPartyId, Reason = trimmedReason, OccurredAt = occurredAt,
            TermsFingerprint = termsFingerprint,
        };
    }
}
