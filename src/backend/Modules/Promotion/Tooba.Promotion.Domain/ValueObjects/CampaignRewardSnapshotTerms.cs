namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Immutable confirmed S11 economics, bound to one exact S12 rule. No runtime authorization.</summary>
public sealed record CampaignRewardSnapshotTerms(
    int Format, int Algorithm, Guid CampaignId, Guid RevisionId, Guid? SellerPartyId,
    string TermsFingerprint, Guid PromotionId, Guid PromotionVersionId, int RuleVersion,
    int CurrencyScale, CampaignContractDocument Document, bool HasCoupon,
    IReadOnlyList<CampaignRewardGiftCommitment> Gifts);

/// <summary>Original approved financial basis, not today's Offer price or a replacement proposal.</summary>
public sealed record CampaignRewardGiftCommitment(
    Guid CommitmentId, Guid BenefitId, Guid? GiftItemId, Guid? TierGiftId, string RowKind,
    Guid ReferenceOfferId, Guid? BundleId, long? BundleRevision, decimal Quantity, Guid SupplierPartyId,
    string Authority, Guid PlanId, string Market, string Currency, int CurrencyScale, int SalesChannel,
    Guid PriceId, long UnitPriceMinor, long TotalMinor, DateTimeOffset CommittedAt,
    IReadOnlyList<CampaignRewardGiftShare> Shares);

/// <summary>The original immutable share, preserving stored allocation order and exact amount.</summary>
public sealed record CampaignRewardGiftShare(Guid ShareId, Guid AllocationId, int AllocationOrder,
    string PartyType, Guid? PartyId, int ShareBps, long ShareAmountMinor);
