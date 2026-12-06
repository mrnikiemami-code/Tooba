namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Separate logical expiration and bounded physical cleanup counts.</summary>
public sealed record CampaignCustomerCleanupReceipt(int ExpiredSessionCount, int DeletedOverlayCount);
