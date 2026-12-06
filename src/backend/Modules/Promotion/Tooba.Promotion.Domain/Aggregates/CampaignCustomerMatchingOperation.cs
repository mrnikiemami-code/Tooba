using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Immutable successful all-matching operation receipt, owned by its edit session.</summary>
public sealed class CampaignCustomerMatchingOperation
{
    private CampaignCustomerMatchingOperation() { }
    /// <summary>Owning session.</summary>
    public Guid SessionId { get; private set; }
    /// <summary>Caller-generated idempotency key, unique within the session.</summary>
    public Guid OperationId { get; private set; }
    /// <summary>Normalized Order predicate fingerprint.</summary>
    public string Fingerprint { get; private set; } = "";
    /// <summary>Revision requested by the caller.</summary>
    public long InputRevision { get; private set; }
    /// <summary>Revision after the successful union.</summary>
    public long ResultRevision { get; private set; }
    /// <summary>Exact number of distinct matching customers.</summary>
    public int MatchingCount { get; private set; }
    /// <summary>Actual number newly selected.</summary>
    public int AddedCount { get; private set; }
    /// <summary>Effective selection count immediately after the operation.</summary>
    public int MemberCount { get; private set; }

    /// <summary>Checks the versioned SHA-256 wire representation without accepting ambiguous case or length.</summary>
    public static bool IsFingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    /// <summary>Creates a receipt only after the edit revision and actual membership count have advanced.</summary>
    public static CampaignCustomerMatchingOperation Create(CampaignCustomerEditSession session, Guid operationId,
        string fingerprint, long inputRevision, int matchingCount, int addedCount)
    {
        if (session is null || operationId == Guid.Empty || !IsFingerprint(fingerprint)
            || inputRevision < 1 || inputRevision == long.MaxValue || session.Revision != inputRevision + 1
            || session.State != "editing" || matchingCount < 0 || matchingCount > CampaignCustomerSelectionSet.MaximumMembers
            || addedCount < 0 || addedCount > matchingCount || addedCount > session.MemberCount)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignCustomerMatchingOperation
        {
            SessionId = session.SessionId, OperationId = operationId, Fingerprint = fingerprint,
            InputRevision = inputRevision, ResultRevision = session.Revision, MatchingCount = matchingCount,
            AddedCount = addedCount, MemberCount = session.MemberCount
        };
    }

    /// <summary>Same key with different input is a conflict, never a new operation.</summary>
    public void RequireReplay(string fingerprint, long inputRevision, int matchingCount)
    {
        if (!string.Equals(Fingerprint, fingerprint, StringComparison.Ordinal)
            || InputRevision != inputRevision || MatchingCount != matchingCount)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }
}
