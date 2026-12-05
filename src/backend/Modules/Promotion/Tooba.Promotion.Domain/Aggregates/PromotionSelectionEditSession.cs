using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Durable edit overlay over one immutable-at-session-start selection-set revision.
/// Staged membership is stored separately; cancel never mutates the underlying set.
/// </summary>
public sealed class PromotionSelectionEditSession
{
    private PromotionSelectionEditSession() { }

/// <summary>Promotion customer selection public member.</summary>
    public Guid SessionId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public Guid SelectionSetId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public long BaseVersionRevision { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public long BaseSetRevision { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public int MemberCount { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public string State { get; private set; } = "editing";
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

/// <summary>Promotion customer selection public member.</summary>
    public bool IsActiveAt(DateTimeOffset now) => State == "editing" && ExpiresAt > now;

/// <summary>Promotion customer selection public member.</summary>
    public static PromotionSelectionEditSession Create(Guid id, PromotionConditionSelectionSet set,
        long versionRevision, DateTimeOffset now, TimeSpan lifetime)
    {
        if (id == Guid.Empty || set is null || versionRevision < 1 || lifetime <= TimeSpan.Zero
            || lifetime > TimeSpan.FromHours(4))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new PromotionSelectionEditSession
        {
            SessionId = id,
            SelectionSetId = set.SelectionSetId,
            BaseVersionRevision = versionRevision,
            BaseSetRevision = set.Revision,
            Revision = 1,
            MemberCount = set.MemberCount,
            State = "editing",
            CreatedAt = now,
            ExpiresAt = now.Add(lifetime)
        };
    }

/// <summary>Promotion customer selection public member.</summary>
    public void ApplyDelta(long expectedRevision, int added, int removed, DateTimeOffset now)
    {
        RequireEditable(now);
        if (Revision != expectedRevision || Revision == long.MaxValue || added < 0 || removed < 0
            || removed > MemberCount || added > int.MaxValue - (MemberCount - removed))
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

        MemberCount = MemberCount - removed + added;
        Revision++;
    }

/// <summary>Promotion customer selection public member.</summary>
    public void Confirm(long expectedRevision, long currentVersionRevision, long currentSetRevision, DateTimeOffset now)
    {
        RequireEditable(now);
        if (Revision != expectedRevision || BaseVersionRevision != currentVersionRevision
            || BaseSetRevision != currentSetRevision)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        State = "confirmed";
        ClosedAt = now;
    }

/// <summary>Promotion customer selection public member.</summary>
    public void Cancel(long expectedRevision, DateTimeOffset now)
    {
        RequireEditable(now);
        if (Revision != expectedRevision)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        State = "cancelled";
        ClosedAt = now;
    }

/// <summary>Promotion customer selection public member.</summary>
    public void Expire(DateTimeOffset now)
    {
        if (State != "editing" || ExpiresAt > now) return;
        State = "expired";
        ClosedAt = now;
    }

    private void RequireEditable(DateTimeOffset now)
    {
        if (now < CreatedAt || !IsActiveAt(now))
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }
}
