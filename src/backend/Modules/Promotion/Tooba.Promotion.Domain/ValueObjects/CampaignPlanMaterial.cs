namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Verified subject binding from the owner. GuestBinding is an opaque owner reference, never the guest secret.</summary>
public sealed record CampaignPlanSubject(Guid? ActorUserId, Guid? CustomerId, Guid? GuestBinding);

/// <summary>Stable accepted scenario. AcceptedFrom/Until are fixed in the intent; evaluation time is deliberately absent.</summary>
public sealed record CampaignPlanHeader(CampaignPolicyScope Scope, CampaignPlanSubject Subject,
    Guid CartId, int CartVersion, Guid CheckoutId, Guid OrderIntentId, string Currency, int CurrencyScale,
    CampaignPolicyIdentity Policy, long Generation, DateTimeOffset AcceptedFrom, DateTimeOffset AcceptedUntil);

/// <summary>هویت و نسخه مدرک منبع مالک.</summary>
public sealed record CampaignPlanSource(string Authority, string Reference, string Version,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);

/// <summary>Version and price provenance of each authoritative paid line, including exact bundle composition identity.</summary>
public sealed record CampaignPlanPaidLine(Guid LineId, Guid SellerId, Guid? OfferId, Guid? VariantId,
    Guid? ProductId, Guid? BundleId, long? BundleRevision, string? BundleFingerprint,
    decimal Quantity, int QuantityPrecision, Guid PriceId, string PriceAuthority, string PriceVersion,
    DateTimeOffset PriceValidFrom, DateTimeOffset? PriceValidTo, Guid? MerchandisingCampaignId,
    long UnitPriceMinor, long OriginalMinor);

/// <summary>Exact candidate publication and lifecycle identity, including non-winners that affect the result.</summary>
public sealed record CampaignPlanRevision(Guid CampaignId, Guid RevisionId, long CommercialRevision,
    Guid PromotionId, Guid PromotionVersionId, int RuleVersion, string TermsFingerprint, string PayloadHash,
    Guid? SellerId, long PublicationVersion, long Epoch, bool Selected);

/// <summary>مدرک رضایت فروشنده برای نسخه قرارداد.</summary>
public sealed record CampaignPlanConsent(Guid RevisionId, Guid SellerId, string Role, string ProofReference,
    string TermsFingerprint, DateTimeOffset AcceptedAt, DateTimeOffset? ValidUntil);

/// <summary>دامنه و انتخاب دقیق گروه ارسال.</summary>
public sealed record CampaignPlanShipping(Guid GroupId, Guid SellerId, long SelectionRevision, string MethodCode,
    long OriginalMinor, IReadOnlyList<Guid> LineIds);

/// <summary>Selected gift material includes original and effective owner commitments and replacement proof.</summary>
public sealed record CampaignPlanGift(Guid RevisionId, Guid BenefitId, Guid RowId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid SupplierId, Guid? OfferId, Guid? BundleId, long? BundleRevision,
    string? CompositionFingerprint, string? ReplacementProof, decimal Quantity, int QuantityPrecision,
    long CostMinor, string SupplyVersion);

/// <summary>Typed dimensions keep merchandise, shipping, gift cost, deferred credit and points separate.</summary>
public enum CampaignPlanDimension
{
    /// <summary>بعد پولی کالا.</summary>
    Merchandise = 1,
    /// <summary>بعد هزینه ارسال.</summary>
    Shipping = 2,
    /// <summary>هزینه هدیه؛ مستقل از تخفیف مستقیم.</summary>
    GiftCost = 3,
    /// <summary>اعتبار مالی مؤخر.</summary>
    DeferredCredit = 4,
    /// <summary>امتیاز وفاداری، جدا از مبلغ پولی.</summary>
    LoyaltyPoints = 5
}

/// <summary>Allocation sequence is economic order, not a set; null is distinct from known zero.</summary>
public sealed record CampaignPlanAllocation(Guid RevisionId, Guid BenefitId, Guid AllocationId,
    CampaignPlanDimension Dimension, Guid SellerId, Guid? LineId, Guid? GroupId, Guid? GiftRowId,
    decimal? Quantity, int? QuantityPrecision, long? Original, long Award, long? Remaining);

/// <summary>سهم و تخصیص مالی با مرجع برگشت.</summary>
public sealed record CampaignPlanFunding(Guid RevisionId, Guid BenefitId, Guid PlanId, Guid AllocationId,
    int AllocationOrder, CampaignPlanDimension Dimension, string PartyType, Guid? ProviderId,
    Guid AttributedSellerId, Guid? GiftRowId, int ShareBps, long Minor, long ResidualMinor,
    long PolicyVersion, string ReversalReference);

/// <summary>Canonical full bucket key from capacity owner. Versions for all outcome-relevant buckets are required.</summary>
public sealed record CampaignPlanCapacity(string BucketKey, long Version, long Available, long Demand);

/// <summary>A complete material snapshot prepared by S14-03/05. All amounts are minor integers;
/// quantity uses the exact owner precision. Collections are frozen by the writer before hashing.</summary>
public sealed record CampaignPlanMaterial(CampaignPlanHeader Header,
    IReadOnlyList<CampaignPlanSource> Sources, IReadOnlyList<CampaignPlanPaidLine> PaidLines,
    IReadOnlyList<CampaignPlanRevision> Revisions, IReadOnlyList<CampaignPlanConsent> Consents,
    IReadOnlyList<CampaignPlanShipping> Shipping, Guid? PaymentMethodId, Guid? ProtectedCouponReference,
    IReadOnlyList<CampaignPlanGift> Gifts, IReadOnlyList<CampaignPlanAllocation> Allocations,
    IReadOnlyList<CampaignPlanFunding> Funding, IReadOnlyList<CampaignPlanCapacity> Capacity,
    IReadOnlyList<CampaignGateDecision> Gates, long MerchandiseNetMinor, long ShippingNetMinor,
    long DeferredCreditMinor, long LoyaltyPoints);

/// <summary>Independent stable scenario identity and canonical plan result digest.</summary>
public sealed record CampaignPlanHashes(string PlanId, string PlanFingerprint);
