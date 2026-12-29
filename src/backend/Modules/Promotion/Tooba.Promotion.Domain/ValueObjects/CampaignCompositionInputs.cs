using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact campaign/revision identity in a single currency partition.</summary>
public sealed record CampaignCompositionCandidateId(Guid CampaignId, Guid RevisionId);

/// <summary>Physical and grant resources for which overlap is an invariant, not independent reward arithmetic.</summary>
public enum CampaignCompositionResourceKind
{
    /// <summary>مقدار خط خرید.</summary>
    PaidLine = 1,
    /// <summary>جزء یک نسخه مشخص بسته در خط خرید.</summary>
    PaidBundleComponent,
    /// <summary>گروه ارسال معتبر.</summary>
    ShipmentGroup,
    /// <summary>بعد مزیت با مالکیت انحصاری اثبات‌شده.</summary>
    GrantDimension
}

/// <summary>Paid bundle component keys refer to the parent line and exact bundle revision.
/// Their slices are package ordinals, not independently purchasable component units.</summary>
public sealed record CampaignCompositionResourceKey(CampaignCompositionResourceKind Kind, Guid SellerId, Guid SubjectId,
    Guid? BundleId = null, long? BundleRevision = null, Guid? ComponentOfferId = null, CampaignPlanDimension? Dimension = null);

/// <summary>Authoritative resource bound and scope. Shipment membership is the exact owner group/line association.</summary>
public sealed record CampaignCompositionResourceAuthority(CampaignCompositionResourceKey Key, int Scale,
    long QuantityScaled, string ProofReference, IReadOnlyList<Guid> ShipmentLineIds);

/// <summary>Half-open invariant interval [OffsetScaled, OffsetScaled + QuantityScaled).
/// A candidate must prove an interval is mandatory under any repricing before it can prune another candidate.</summary>
public sealed record CampaignCompositionExclusiveSlice(CampaignCompositionResourceKey Key, int Scale,
    long OffsetScaled, long QuantityScaled);

/// <summary>Owner-approved rank in this complete eligible partition, not arrival order or a GUID.
/// Version/reference/window must bind the exact candidate, scope and policy. Lower rank comes first.</summary>
public sealed record CampaignCompositionSelectionOrder(CampaignCompositionCandidateId CandidateId, long CommercialRevision,
    int Rank, long Version, string ProofReference,
    CampaignPolicyScope Scope, CampaignPolicyIdentity Policy, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>One atomic campaign including every authored benefit. Claims are a normalized union of
/// proven invariant slices; a tentative S13 calculation is NOT such a proof.</summary>
public sealed record CampaignCompositionCandidate(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, CampaignRewardCurrency Currency, Guid? SellerPartyId, bool CombinableWithCampaigns,
    IReadOnlyList<Guid> BenefitIds, IReadOnlyList<Guid> MatchedLineIds, IReadOnlyList<Guid> AuthorizedPaidSellers,
    bool InvariantClaimsComplete, IReadOnlyList<CampaignCompositionExclusiveSlice> InvariantClaims,
    IReadOnlyList<string> RequiredGates, CampaignGateReport? Gates, CampaignCompositionSelectionOrder? SelectionOrder = null);

/// <summary>Complete positive candidates from exactly one verified currency/scale partition.</summary>
public sealed record CampaignCompositionCandidateSet(bool Complete, IReadOnlyList<CampaignCompositionCandidate> Candidates);

/// <summary>Read-only baseline and resource evidence. No current-time lookup inside the engine.</summary>
public sealed record CampaignCompositionAuthorityFacts(bool Complete, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    CampaignRewardCurrency Currency, DateTimeOffset EvaluatedAt, string BaselineFingerprint, long OriginalDirectPayableMinor,
    CampaignPolicyIdentity? CurrentApprovedPolicy, IReadOnlyList<CampaignCompositionResourceAuthority> Resources,
    int? SalesChannel = null, long? ShippingSelectionRevision = null, string? ShippingSelectionProofReference = null);

/// <summary>Supply is one pool for paid stock and extra gifts/components; claim bucket identity comes from its owner.</summary>
public enum CampaignCompositionCapacityKind
{
    /// <summary>موجودی مشترک عرضه‌کننده و Offer.</summary>
    OfferSupply = 1,
    /// <summary>سطل ظرفیت ثبت‌شده مالک.</summary>
    ClaimBucket
}

/// <summary>کلید دقیق ظرفیت؛ مقیاس جداگانه از مالک دریافت می‌شود.</summary>
public sealed record CampaignCompositionCapacityKey(CampaignCompositionCapacityKind Kind,
    Guid? SupplierId = null, Guid? OfferId = null, string? BucketKey = null);

/// <summary>Baseline demand is counted ONCE (paid items); null capacity or an unproved version is not zero.</summary>
public sealed record CampaignCompositionCapacityEntry(CampaignCompositionCapacityKey Key, int Scale,
    long? AvailableUnits, long? BaselineDemand, long? OwnerVersion, string? ProofReference);

/// <summary>تصویر ظرفیت همان مبنا و بخش ارزی، بدون تخصیص یا رزرو.</summary>
public sealed record CampaignCompositionCapacitySnapshot(bool Complete, string BaselineFingerprint,
    CampaignRewardCurrency Currency, IReadOnlyList<CampaignCompositionCapacityEntry> Entries);

/// <summary>Additional demand of the fully recalculated alternative; never include paid baseline a second time.</summary>
public sealed record CampaignCompositionAdditionalDemand(CampaignCompositionCapacityKey Key, int Scale, long Units);

/// <summary>نتیجه محاسبه مستقل یا رد قطعی یک ترکیب.</summary>
public enum CampaignCompositionAlternativeStatus
{
    /// <summary>مدرک کافی نیست.</summary>
    Unknown = 0,
    /// <summary>رد قطعی ترکیب با مدرک معتبر.</summary>
    Rejected,
    /// <summary>محاسبه کامل تشخیصی.</summary>
    Calculated
}

/// <summary>Pure recalculation result bound to one exact alternative and baseline. The commitment
/// fingerprint must cover all actual economic commitments (including grant and funding identities).</summary>
public sealed record CampaignCompositionAlternative(CampaignCompositionAlternativeStatus Status,
    string BaselineFingerprint, CampaignPolicyIdentity Policy, CampaignRewardCurrency Currency,
    IReadOnlyList<CampaignCompositionCandidateId> CandidateIds, long? RemainingDirectPayableMinor = null,
    bool? HasGrant = null, string? CommitmentFingerprint = null,
    IReadOnlyList<CampaignCompositionAdditionalDemand>? AdditionalDemands = null);

/// <summary>وضعیت نهایی جست‌وجو در یک بخش ارزی؛ مجوز تعهد نیست.</summary>
public enum CampaignCompositionStatus
{
    /// <summary>ورودی یا محاسبه اثبات نشده است.</summary>
    IncompleteFacts = 0,
    /// <summary>سیاست یا ترتیب حل تعارض مجاز نیست.</summary>
    PolicyBlocked,
    /// <summary>سقف فنی به پایان رسیده است.</summary>
    ResourceLimit,
    /// <summary>پس از جست‌وجوی کامل مزیت مجاز وجود ندارد.</summary>
    NoEligible,
    /// <summary>بهترین نتیجه تشخیصی پس از بررسی کامل.</summary>
    Evaluated
}

/// <summary>علت دقیق نتیجه داخلی ترکیب.</summary>
public enum CampaignCompositionReason
{
    /// <summary>ورودی ناقص یا ناسازگار.</summary>
    UnprovedInput = 0,
    /// <summary>سیاست معتبر و جاری نیست.</summary>
    MissingOrStalePolicy,
    /// <summary>مدرک گیت‌ها کامل نیست.</summary>
    MissingGateEvidence,
    /// <summary>ظرفیت اثبات نشده است.</summary>
    UnprovedCapacity,
    /// <summary>بازمحاسبه کامل اثبات نشده است.</summary>
    UnprovedRecalculation,
    /// <summary>تساوی مبلغ با تعهد متفاوت.</summary>
    DifferentCommitmentsTie,
    /// <summary>اتمام بودجه عملیاتی.</summary>
    ResourceExhausted,
    /// <summary>هیچ مزیت مجاز ایجاد نمی‌شود.</summary>
    NoGrant,
    /// <summary>بیشینه قطعی طبق هدف مصوب.</summary>
    ExactMaximum,
    /// <summary>اولین مزیت معتبر طبق ترتیب مصوب.</summary>
    FirstEligible
}

/// <summary>Diagnostic winner only. Does not grant, reserve or create a checkout price.</summary>
public sealed record CampaignCompositionWinner(IReadOnlyList<CampaignCompositionCandidateId> CandidateIds,
    long RemainingDirectPayableMinor, long DirectReductionMinor, string CommitmentFingerprint,
    IReadOnlyList<CampaignCompositionAdditionalDemand> AdditionalDemands);

/// <summary>نتیجه تشخیصی؛ فقط Evaluated دارای winner است.</summary>
public sealed record CampaignCompositionResult(CampaignCompositionStatus Status, CampaignCompositionReason Reason,
    CampaignCompositionWinner? Winner = null);
