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
}
