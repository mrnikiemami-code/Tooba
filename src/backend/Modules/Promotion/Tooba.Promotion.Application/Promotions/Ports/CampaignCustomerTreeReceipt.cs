using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Bounded authored topology and campaign revision; no bulk selection membership.</summary>
public sealed record CampaignCustomerTreeReceipt(CampaignCustomerTreeDefinition? Definition, long CampaignRevision);

/// <summary>Committed criterion reference used to reopen a session after reload; zero revision means no persisted set.</summary>
public sealed record CampaignCustomerCommittedSelection(string Side, Guid CriterionId, Guid? SelectionSetId,
    int MemberCount, long SetRevision, long CampaignRevision);
