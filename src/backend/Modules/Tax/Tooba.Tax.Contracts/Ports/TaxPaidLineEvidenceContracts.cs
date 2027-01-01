using Tooba.BuildingBlocks;
using Tooba.Tax.Contracts.Dtos;

namespace Tooba.Tax.Contracts.Ports;

/// <summary>Server-owned accepted goods basis. The total net line is already reconciled
/// from original minor units minus actual commercial discount; quantity must not be
/// multiplied a second time. No taxpayer rule, rate, namespace, or authority is supplied.</summary>
public sealed record TaxPaidLineEvidenceRequest(Guid CartId, int CartVersion, Guid CartLineId,
    Guid OfferId, Guid PriceId, Guid SellerPartyId, string Jurisdiction, string Market, string Currency,
    int CurrencyScale, long OriginalMinor, long DiscountMinor, long NetMinor, DateTimeOffset At,
    QuantityRoundingMode RoundingMode);

/// <summary>Resolved Tax database scope. The Order owner separately binds its store,
/// checkout and accepted actor; no connection reference or credentials cross this contract.</summary>
public sealed record TaxEvidenceScope(string DeploymentId, ToobaEdition Edition, string? TenantId);

/// <summary>Explicit evidence status. Default/absence never implies zero tax.</summary>
public enum TaxPaidLineEvidenceStatus
{
    /// <summary>Missing authority, incomplete input, scope or evidence.</summary>
    Unavailable = 0,
    /// <summary>One successful calculation on the exact net paid-line basis, not D02 approval.</summary>
    Calculated = 1,
    /// <summary>No applicable classified effective rule; do not materialize.</summary>
    NoApplicableRule = 2,
    /// <summary>Invalid input, ambiguous calculation, or inconsistent evidence.</summary>
    CalculationError = 3
}

/// <summary>Actual selected rule content at calculation, not a reference to today's mutable
/// rule. Rule content fingerprint identifies this version; it is not a monotonic DB revision.
/// The existing rule outcome distinguishes taxable, exempt and zero-rated.</summary>
public sealed record TaxFrozenRuleEvidence(Guid RuleId, Guid CategoryId, string Jurisdiction, string Market,
    TaxOutcome Outcome, decimal ConfiguredRate, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
    int Specificity, bool TrustedOverrideEnabled, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>Immutable schema-1 calculation evidence for one net paid line. Amounts are native
/// integer minor units. Tax is separate from paid consideration. No gift, shipping, other charge,
/// co-funding tax basis or historical adjustment policy is determined by this result.
/// Order must freeze it with its independently approved D02 policy and accepted checkout.
/// Fingerprints provide integrity, not an owner authorization or digital signature.</summary>
public sealed record TaxPaidLineEvidence(int SchemaVersion, string CalculationVersion, TaxEvidenceScope Scope,
    TaxPaidLineEvidenceRequest Basis, TaxFrozenRuleEvidence Rule, string RuleFingerprint,
    long TaxMinor, long InclusiveMinor, string EvidenceFingerprint);

/// <summary>Only Calculated with non-null, complete evidence is a calculation success.</summary>
public sealed record TaxPaidLineEvidenceResult(TaxPaidLineEvidenceStatus Status, TaxPaidLineEvidence? Evidence);

/// <summary>Read-only Tax-owned evidence for the existing net-goods calculation.
/// Never substitutes for D02 owner approval, Order acceptance, payment, or refund authorization.
/// This additive owner calculation does not enable other tax dimensions or modify ITaxCalculator.</summary>
public interface ITaxPaidLineEvidenceCalculator
{
    /// <summary>Returns exact versioned evidence from the same classified rule calculation.</summary>
    Task<TaxPaidLineEvidenceResult> CalculateAsync(TaxPaidLineEvidenceRequest request, CancellationToken cancellationToken);
}
