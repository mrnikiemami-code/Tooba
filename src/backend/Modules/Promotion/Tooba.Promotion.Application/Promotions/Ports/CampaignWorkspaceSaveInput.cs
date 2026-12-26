using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Opened selection-set identity and concurrency token, never an authority grant.</summary>
public sealed record CampaignWorkspaceOpenedCustomerSet(string Side, Guid CriterionId, Guid? SelectionSetId,
    long SetRevision, int MemberCount);

public sealed record CampaignWorkspaceMatchingSelection(GridQueryRequest Query, int ExpectedMatchingCount, string Fingerprint);

/// <summary>Bounded edit relative to the opened committed set, applied inside the workspace transaction.</summary>
public sealed record CampaignWorkspaceStagedSelection(bool Clear, IReadOnlyList<Guid> Add, IReadOnlyList<Guid> Remove,
    CampaignWorkspaceMatchingSelection? Matching = null);

/// <summary>Preserve an unchanged server-owned set, or replace it with explicit ids and an optional
/// previously confirmed matching query. Membership ids are not stored in the tree.</summary>
public sealed record CampaignWorkspaceCustomerSelection(string Side, Guid CriterionId, bool Preserve,
    IReadOnlyList<Guid> CustomerIds, CampaignWorkspaceMatchingSelection? Matching = null,
    CampaignWorkspaceStagedSelection? Staged = null);

/// <summary>One approved rule editor. Null identities mean the first rule of a genuinely empty campaign.</summary>
public sealed record CampaignWorkspaceRuleEdit(Guid? PromotionId, Guid? VersionId, long? ExpectedVersionRevision,
    string Name, string Locale, PromotionConditionReplacementNode Root);

public sealed record CampaignWorkspaceSaveInput(long ExpectedRevision, Guid? OpenedRevisionId,
    string Name, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string? Market,
    CampaignContractDocument Document, CampaignContractProfile? Profile,
    CampaignCustomerTreeDefinition CustomerTree, IReadOnlyList<CampaignWorkspaceOpenedCustomerSet> OpenedCustomerSets,
    IReadOnlyList<CampaignWorkspaceCustomerSelection> CustomerSelections, CampaignWorkspaceRuleEdit Rule);
