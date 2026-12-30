namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Frozen owner gate IDs from S11. Local S13 proof gates remain distinct, not substituted.</summary>
public static class CampaignExecutionGateCatalog
{
    /// <summary>شناسه‌های ثابت گیت‌های مصوب مالک.</summary>
    public static IReadOnlyList<string> OwnerGates { get; } = Array.AsReadOnly(new[]
    {
        "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
        "GATE-BUNDLE-CATALOG-CONTRACT",
        "GATE-CHOOSE-N",
        "GATE-COMPOSITION-CONFLICT",
        "GATE-COUPON-CODE-POLICY",
        "GATE-COUPON-ORDERING-EXCLUSIVITY",
        "GATE-CREDIT-REDEMPTION-RELEASE",
        "GATE-GIFT-SUPPLY-VALUATION-CONTRACT",
        "GATE-LOYALTY-PROGRAM-FUNDING",
        "GATE-MARGINAL-TIER",
        "GATE-PARTICIPATION-LIFECYCLE-EDGES",
        "GATE-PARTNER-MASTER-REGISTRY",
        "GATE-REFUND-ALLOCATION",
        "GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD",
        "GATE-SHIPPING-QUOTE-SCOPE",
        "GATE-TAX-ORDERING"
    });

    /// <summary>شناسه‌های گیت‌های اثبات محلی S13.</summary>
    public static IReadOnlyList<string> LocalProofGates { get; } = Array.AsReadOnly(new[]
    {
        "GATE-GIFT-CHOICE-SCOPE",
        "GATE-GIFT-REPEAT-SCOPE-PROOF",
        "GATE-SETPRICE-QUANTITY-SCOPE-PROOF",
        "GATE-TIER-QUANTITY-SCOPE-PROOF"
    });

    /// <summary>گیت‌های الزامی همه ارزیابی‌های اقتصادی.</summary>
    public static IReadOnlyList<string> AlwaysRequired { get; } = Array.AsReadOnly(new[]
    {
        "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
        "GATE-COMPOSITION-CONFLICT",
        "GATE-REFUND-ALLOCATION",
        "GATE-TAX-ORDERING"
    });

    private static readonly HashSet<string> Known = new(OwnerGates.Concat(LocalProofGates), StringComparer.Ordinal);

    /// <summary>شناخته‌شدن شناسه گیت را بررسی می‌کند.</summary>
    public static bool IsKnown(string id) => Known.Contains(id);
}

/// <summary>وضعیت احراز گیت.</summary>
public enum CampaignGateStatus
{
    /// <summary>مدرک معتبر برای عبور از گیت وجود ندارد.</summary>
    Blocked = 0,
    /// <summary>گیت با مدرک مصوب و معتبر تأیید شده است.</summary>
    SatisfiedByApprovedEvidence = 1
}
/// <summary>دلیل نتیجه گیت.</summary>
public enum CampaignGateReason
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>شناسه گیت شناخته‌شده نیست.</summary>
    UnknownGate,
    /// <summary>دامنه یا هویت درخواست نامعتبر است.</summary>
    InvalidContext,
    /// <summary>سیاست مصوب غایب یا منقضی است.</summary>
    MissingOrStalePolicy,
    /// <summary>تأییدکننده گیت موجود نیست.</summary>
    MissingVerifier,
    /// <summary>بیش از یک تأییدکننده برای گیت وجود دارد.</summary>
    AmbiguousVerifier,
    /// <summary>مدرک معتبر گیت موجود نیست.</summary>
    MissingOrInvalidEvidence,
    /// <summary>مدرک دقیق بررسی و تأیید شده است.</summary>
    Verified
}

/// <summary>Scope of one verified campaign revision. The current approved policy identity is resolved by the server.</summary>
public sealed record CampaignGateContext(Guid CampaignId, Guid RevisionId, long CommercialRevision,
    CampaignPolicyScope Scope, CampaignPolicyIdentity? CurrentApprovedPolicy, DateTimeOffset At);

/// <summary>Output of one gate-specific verifier. A claim cannot take this proof from a client or a DTO.</summary>
public sealed record CampaignGateEvidence(string GateId, Guid CampaignId, Guid RevisionId, long CommercialRevision,
    CampaignPolicyScope Scope, CampaignPolicyIdentity Policy, string ProofReference,
    DateTimeOffset EffectiveFrom, DateTimeOffset EffectiveTo);

/// <summary>Auditable per-applicable-gate conclusion, including blocked and unrecognized IDs.</summary>
public sealed record CampaignGateDecision(string GateId, CampaignGateStatus Status, CampaignGateReason Reason,
    Guid CampaignId, Guid RevisionId, long CommercialRevision, CampaignPolicyScope Scope,
    CampaignPolicyIdentity? Policy, string? ProofReference, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo);

/// <summary>Internal gate report. Passing this report alone is never economic admission.</summary>
public sealed class CampaignGateReport
{
    internal CampaignGateReport(IReadOnlyList<CampaignGateDecision> decisions) => Decisions = decisions;
    /// <summary>نتیجه هر گیت با مدرک مستقل آن.</summary>
    public IReadOnlyList<CampaignGateDecision> Decisions { get; }
    /// <summary>فقط گزارش کامل و تأییدشده از تمام گیت‌ها را مشخص می‌کند.</summary>
    public bool AllSatisfied => Decisions.Count > 0
        && Decisions.All(d => d.Status == CampaignGateStatus.SatisfiedByApprovedEvidence);
}
