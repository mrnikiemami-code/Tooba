using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Actor-owned sparse edit over a campaign criterion. BaseSetRevision zero means a new criterion.</summary>
public sealed class CampaignCustomerEditSession
{
    private CampaignCustomerEditSession() { }
/// <summary>Promotion domain public member.</summary>
    public Guid SessionId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CampaignId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid ActorUserId { get; private set; }
    /// <summary>Immutable authorization population identity; null only for legacy unbound sessions.</summary>
    public string? DirectoryScopeFingerprint { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CriterionId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public string Side { get; private set; } = "";
/// <summary>Promotion domain public member.</summary>
    public Guid SelectionSetId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long BaseCampaignRevision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long BaseSetRevision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public int MemberCount { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public string State { get; private set; } = "editing";
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static CampaignCustomerEditSession Create(Guid sessionId, Guid actorUserId,
        CommercialCampaign campaign, string side, Guid criterionId, CampaignCustomerSelectionSet? set,
        DateTimeOffset now)
    {
        if (sessionId == Guid.Empty || actorUserId == Guid.Empty || campaign is null
            || criterionId == Guid.Empty || (side != CampaignCustomerSelectionSet.Include && side != CampaignCustomerSelectionSet.Exclude)
            || (set is not null && (set.CampaignId != campaign.CampaignId || set.Side != side || set.CriterionId != criterionId)))
            Invalid();
        return new CampaignCustomerEditSession
        {
            SessionId = sessionId, ActorUserId = actorUserId, CampaignId = campaign.CampaignId,
            Side = side, CriterionId = criterionId, SelectionSetId = set?.SelectionSetId ?? sessionId,
            BaseCampaignRevision = campaign.Revision, BaseSetRevision = set?.Revision ?? 0,
            Revision = 1, MemberCount = set?.MemberCount ?? 0, State = "editing",
            CreatedAt = now, ExpiresAt = now.AddHours(2)
        };
    }

/// <summary>Promotion domain public member.</summary>
    public bool IsActiveAt(DateTimeOffset now) => State == "editing" && now >= CreatedAt && now < ExpiresAt;

/// <summary>Promotion domain public member.</summary>
    public void RequireBase(CommercialCampaign campaign, CampaignCustomerSelectionSet? set)
    {
        if (campaign.CampaignId != CampaignId || campaign.Revision != BaseCampaignRevision
            || (set?.Revision ?? 0) != BaseSetRevision
            || (set is not null && (set.SelectionSetId != SelectionSetId || set.CampaignId != CampaignId
                || set.Side != Side || set.CriterionId != CriterionId)))
            Conflict();
    }

/// <summary>Promotion domain public member.</summary>
    public void ApplyDelta(long expectedRevision, int added, int removed, DateTimeOffset now)
    {
        RequireActive(expectedRevision, now);
        if (added < 0 || removed < 0 || removed > MemberCount
            || (long)MemberCount - removed + added > CampaignCustomerSelectionSet.MaximumMembers) Invalid();
        MemberCount = MemberCount - removed + added;
        Revision++;
    }

/// <summary>Promotion domain public member.</summary>
    public void Confirm(long expectedRevision, CommercialCampaign campaign,
        CampaignCustomerSelectionSet? set, int actualAdded, int actualRemoved, DateTimeOffset now)
    {
        RequireActive(expectedRevision, now);
        RequireBase(campaign, set);
        if (actualAdded < 0 || actualRemoved < 0 || actualRemoved > (set?.MemberCount ?? 0)
            || (long)(set?.MemberCount ?? 0) + actualAdded - actualRemoved != MemberCount) Invalid();
        Close("confirmed", now);
    }

/// <summary>Promotion domain public member.</summary>
    public void Cancel(long expectedRevision, DateTimeOffset now)
    {
        RequireActive(expectedRevision, now);
        Close("cancelled", now);
    }

/// <summary>Promotion domain public member.</summary>
    public void Expire(DateTimeOffset now)
    {
        if (State != "editing" || now < ExpiresAt) return;
        if (Revision == long.MaxValue) Conflict();
        Close("expired", now);
    }

/// <summary>Promotion domain public member.</summary>
    public bool IsReplay(string state, long expectedRevision) =>
        State == state && expectedRevision >= 1 && Revision - 1 == expectedRevision;

    /// <summary>Bind only a freshly created session; never upgrade a persisted legacy session.</summary>
    public void BindDirectoryScope(string fingerprint)
    {
        if (DirectoryScopeFingerprint is not null || Revision != 1 || State != "editing"
            || !CampaignCustomerMatchingOperation.IsFingerprint(fingerprint)) Invalid();
        DirectoryScopeFingerprint = fingerprint;
    }

    /// <summary>Reject unknown or changed directory population without returning session data.</summary>
    public void RequireDirectoryScope(string fingerprint)
    {
        if (DirectoryScopeFingerprint is null || !string.Equals(DirectoryScopeFingerprint, fingerprint, StringComparison.Ordinal))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private void RequireActive(long expectedRevision, DateTimeOffset now)
    {
        if (!IsActiveAt(now) || Revision != expectedRevision || Revision == long.MaxValue) Conflict();
    }

    private void Close(string state, DateTimeOffset now)
    {
        State = state;
        ClosedAt = now;
        Revision++;
    }

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    private static void Conflict() => throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
}
