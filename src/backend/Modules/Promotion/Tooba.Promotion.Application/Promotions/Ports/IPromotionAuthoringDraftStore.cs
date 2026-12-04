namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Internal draft identity boundary; caller must derive owner from authenticated scope.</summary>
public interface IPromotionAuthoringDraftStore
{
    Task<PromotionAuthoringDraft> CreateAsync(Guid? authorizedSellerId, string name,
        DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, CancellationToken token);
    Task<PromotionAuthoringDraft> GetAsync(PromotionMembershipScope scope, CancellationToken token);
}

/// <summary>Bounded identity receipt; condition membership never travels with draft metadata.</summary>
public sealed record PromotionAuthoringDraft(Guid PromotionId, Guid VersionId, Guid RootNodeId,
    int VersionNumber, long Revision, string Name, Guid? SellerPartyId,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, Guid? CampaignId = null);
