namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Frozen owner gate IDs from S11. Local S13 proof gates remain distinct, not substituted.</summary>
public static class CampaignExecutionGateCatalog
{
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

    public static IReadOnlyList<string> LocalProofGates { get; } = Array.AsReadOnly(new[]
    {
        "GATE-GIFT-CHOICE-SCOPE",
        "GATE-GIFT-REPEAT-SCOPE-PROOF",
        "GATE-SETPRICE-QUANTITY-SCOPE-PROOF",
        "GATE-TIER-QUANTITY-SCOPE-PROOF"
    });

    public static IReadOnlyList<string> AlwaysRequired { get; } = Array.AsReadOnly(new[]
    {
        "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
        "GATE-COMPOSITION-CONFLICT",
        "GATE-REFUND-ALLOCATION",
        "GATE-TAX-ORDERING"
    });

    private static readonly HashSet<string> Known = new(OwnerGates.Concat(LocalProofGates), StringComparer.Ordinal);

    public static bool IsKnown(string id) => Known.Contains(id);
}

public enum CampaignGateStatus { Blocked = 0, SatisfiedByApprovedEvidence = 1 }
public enum CampaignGateReason
{
    Unspecified = 0,
    UnknownGate,
    InvalidContext,
    MissingOrStalePolicy,
    MissingVerifier,
    AmbiguousVerifier,
    MissingOrInvalidEvidence,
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
    public IReadOnlyList<CampaignGateDecision> Decisions { get; }
    public bool AllSatisfied => Decisions.Count > 0
        && Decisions.All(d => d.Status == CampaignGateStatus.SatisfiedByApprovedEvidence);
}
