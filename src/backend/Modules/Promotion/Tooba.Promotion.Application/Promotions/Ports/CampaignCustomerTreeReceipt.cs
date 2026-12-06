using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Bounded authored topology and campaign revision; no bulk selection membership.</summary>
public sealed record CampaignCustomerTreeReceipt(CampaignCustomerTreeDefinition? Definition, long CampaignRevision);
