using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>خط واقعی کل سبد (نه فقط خطوط یک نامزد) و facts همان خواندن مالک. نبود proof، null باقی می‌ماند.</summary>
public sealed record CampaignCompositionPaidInput(CampaignEligiblePurchase Purchase, CampaignRewardPaidLineFacts? OwnerFacts);

/// <summary>هسته شناسه‌های نامزد؛ RevisionNumber در Header فقط نسخه S11 است، نه CommercialRevision اقتصادی S14.
/// این داده عمداً CampaignCompositionCandidate نیست: invariant claims، policy و gate proof هنوز تأیید نشده‌اند.</summary>
public sealed record CampaignCompositionCandidateSeed(CampaignCompositionCandidateId Id,
    CampaignCompositionRevisionHeader Header, string PayloadHash,
    IReadOnlyList<Guid> BenefitIds, IReadOnlyList<Guid> MatchedLineIds, IReadOnlyList<Guid> AuthorizedPaidSellers,
    IReadOnlyList<CampaignCompositionSellingConsent> SellingConsents,
    IReadOnlyList<CampaignEligibilitySourceVersion> SourceVersions,
    IReadOnlyList<string> RequiredGates, IReadOnlyList<string> UnresolvedGates,
    CampaignCompositionPriceProofSeed? PriceProofs = null,
    CampaignCompositionGiftProofSeed? GiftProofs = null);

/// <summary>Actual final-fenced gift binding, supply and explicit choice material. No granted gift,
/// published CommercialRevision or versioned capacity is inferred. The outer projection binds cart/time.</summary>
public sealed record CampaignCompositionGiftProofSeed(CampaignCompositionCandidateId Id,
    long SourceRevisionNumber, string TermsFingerprint, string PayloadHash, int SalesChannel,
    CampaignRewardCandidateFacts Facts, IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> Choices);

/// <summary>Request-local price evidence retained from the same final-fenced S13 read.
/// Header.RevisionNumber is NOT CommercialRevision; the economic publication binding remains S14-07.
/// Missing proof rows remain missing. This is not a fresh capacity version or execution approval.</summary>
public sealed record CampaignCompositionPriceProofSeed(CampaignCompositionCandidateId Id,
    long SourceRevisionNumber, string TermsFingerprint, string PayloadHash,
    IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> Unit,
    IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof> EconomicBundle);

/// <summary>کلید و مقدار قطعی از منابع خوانده‌شده (bundle component در واحد بسته والد).
/// نه invariant slice و نه مجوز رزرو؛ نسخه/مرجع اقتصادی در S14-05/07 اضافه می‌شود.</summary>
public sealed record CampaignCompositionResourceSeed(CampaignCompositionResourceKey Key, int Scale,
    long QuantityScaled, IReadOnlyList<Guid> ShipmentLineIds);

/// <summary>مرز مستقل یک ارز. Scale نامعلوم (مثلاً همه تصمیم‌ها false و هیچ خواندن رجیستری لازم نبوده)
/// اجازه ساخت مبنای مالی نمی‌دهد. هیچ ظرفیت، claim یا تخفیف مستقل به‌عنوان تعهد تفسیر نمی‌شود.</summary>
public sealed record CampaignCompositionPartitionInput(string Currency, int? CurrencyScale,
    IReadOnlyList<CampaignCompositionPaidInput> PaidLines,
    IReadOnlyList<CampaignCompositionShippingGroup> ShippingGroups,
    IReadOnlyList<CampaignCompositionCandidateSeed> Candidates,
    IReadOnlyList<Guid> NegativeRevisionIds,
    IReadOnlyList<CampaignCompositionResourceSeed>? ResourceSeeds,
    CampaignSelectedMerchandisePreparation? MerchandisePreparation = null);

/// <summary>Projection داخلی پس از final fence؛ نه AuthorityFacts و نه مجوز اجرای موتور ترکیب.
/// همه ارزها حتی پارتیشن بدون نامزد حفظ می‌شوند؛ Scope فاقد StoreId معتبر، null است.</summary>
public sealed record CampaignCompositionBatchProjection(Guid CartId, int CartVersion, DateTimeOffset EvaluatedAt,
    CampaignPolicyScope? Scope, IReadOnlyList<CampaignCompositionPartitionInput> Partitions);
