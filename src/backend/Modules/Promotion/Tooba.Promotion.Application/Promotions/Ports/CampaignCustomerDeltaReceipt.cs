namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Actual effective membership changes and resulting session revision; contains no member identities.</summary>
public sealed record CampaignCustomerDeltaReceipt(CampaignCustomerEditSnapshot Session, int AddedCount, int RemovedCount);
