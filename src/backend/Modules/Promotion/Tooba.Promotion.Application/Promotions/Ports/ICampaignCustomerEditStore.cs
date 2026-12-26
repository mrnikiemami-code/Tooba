namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Internal trusted caller context; endpoints must resolve actor and seller from authorization, never JSON.</summary>
public sealed record CampaignCustomerEditScope(PromotionCampaignScope Campaign, Guid ActorUserId);

public sealed record CampaignCustomerEditSnapshot(Guid SessionId, Guid SelectionSetId, Guid CriterionId,
    string Side, long BaseCampaignRevision, long BaseSetRevision, long Revision, int MemberCount,
    string State, DateTimeOffset ExpiresAt, long? CommittedCampaignRevision, long? CommittedSetRevision);

public interface ICampaignCustomerEditStore
{
    Task<CampaignCustomerTreeReceipt> SaveTreeAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        long expectedCampaignRevision, Tooba.Promotion.Domain.Aggregates.CampaignCustomerTreeDefinition definition, CancellationToken token);
    Task<CampaignCustomerTreeReceipt> ReadTreeAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, CancellationToken token);
    /// <summary>Independently reads a committed direct criterion reference and exact stored count, never member IDs.</summary>
    Task<CampaignCustomerCommittedSelection> InspectCommittedSelectionAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, string side, Guid criterionId, CancellationToken token);
    Task<CampaignCustomerEditSnapshot> BeginAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid requestId, string side,
        Guid criterionId, long expectedCampaignRevision, long expectedSetRevision, CancellationToken token, bool allowDraftCriterion = false);
    Task<CampaignCustomerEditSnapshot> GetAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId, CancellationToken token);
    /// <summary>Stages the union with an already-authorized, distinct customer stream; never commits campaign membership.</summary>
    Task<CampaignCustomerAllMatchingReceipt> SelectAllMatchingAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, Guid operationId, long expectedRevision,
        int expectedMatchingCount, string confirmedFingerprint, CampaignCustomerMatchingPlan plan, CancellationToken token);
    /// <summary>Stages up to 200 distinct explicit additions/removals in total.</summary>
    Task<CampaignCustomerDeltaReceipt> ApplyDeltaAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, Guid operationId, long expectedRevision, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token);
    /// <summary>Stages an empty effective selection without committing changes to the campaign.</summary>
    Task<CampaignCustomerDeltaReceipt> ClearAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, Guid operationId, long expectedRevision, CancellationToken token);
    Task<CampaignCustomerDirectoryPage> ReadCandidatesAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, long expectedRevision, Tooba.BuildingBlocks.Grid.GridQueryRequest query, CancellationToken token);
    Task<CampaignCustomerDirectoryPage> ReadSelectedAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, long expectedRevision, Tooba.BuildingBlocks.Grid.GridQueryRequest query, CancellationToken token);
    Task<CampaignCustomerProbeReceipt> ProbeAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, long expectedRevision, IReadOnlyCollection<Guid> ids, CancellationToken token);
    /// <summary>Internal bounded maintenance, never a customer-facing endpoint. Keeps terminal receipts.</summary>
    Task<CampaignCustomerCleanupReceipt> CleanupExpiredAsync(int batchSize, CancellationToken token);
    Task<CampaignCustomerEditSnapshot> ConfirmAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId,
        long expectedRevision, CancellationToken token);
    Task<CampaignCustomerEditSnapshot> CancelAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId,
        long expectedRevision, CancellationToken token);
}
