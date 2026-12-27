namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Internal authenticated campaign scope. Null caller seller is reserved for authorized admins.</summary>
public sealed record PromotionCampaignScope(Guid CampaignId, Guid? CallerSellerId, Guid? OwnerSellerId = null)
{
    public Guid? EffectiveOwnerSellerId => OwnerSellerId ?? CallerSellerId;
}

public sealed record PromotionCampaignDraft(Guid CampaignId, Guid? SellerPartyId, string Name,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, long Revision, PromotionCampaignListSummary? Summary = null);

/// <summary>Scalar metadata from the latest contract revision; never contains members or economic terms.</summary>
public sealed record PromotionCampaignListSummary(string Lifecycle, string Name,
    IReadOnlyDictionary<string, string>? LocalizedNames, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
    string? BudgetMode, long? BudgetCapMinor)
{
    /// <summary>Authoritative localized display value for grid queries.</summary>
    public string? DisplayName { get; init; }
}

public sealed record PromotionCampaignRuleReceipt(PromotionAuthoringDraft Rule, long CampaignRevision);
public sealed record PromotionCampaignRulePage(IReadOnlyList<PromotionAuthoringDraft> Rows, int TotalCount,
    long CampaignRevision);

public sealed record PromotionCampaignDraftPage(IReadOnlyList<PromotionCampaignDraft> Rows, int TotalCount, int Page, int PageSize);

public interface IPromotionCampaignDraftStore
{
    Task<PromotionCampaignDraft> CreateAsync(Guid? authorizedOwnerSellerId, string name,
        DateTimeOffset from, DateTimeOffset? to, CancellationToken token, Guid? creationId = null);
    Task<PromotionCampaignDraftPage> ListAsync(Guid? authorizedOwnerSellerId, int page, int pageSize, CancellationToken token);
    Task<PromotionCampaignDraftPage> ListSellerOwnedAsync(int page, int pageSize, CancellationToken token);
    Task<PromotionCampaignDraft> GetAsync(PromotionCampaignScope scope, CancellationToken token);
    Task<PromotionCampaignRuleReceipt> AppendRuleAsync(PromotionCampaignScope scope, string name,
        long expectedRevision, CancellationToken token);
    Task<PromotionCampaignRulePage> ReadRulesAsync(PromotionCampaignScope scope, int page, int pageSize,
        CancellationToken token);
}
