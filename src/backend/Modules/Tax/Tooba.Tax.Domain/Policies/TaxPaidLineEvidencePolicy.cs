using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Aggregates;
using Tooba.Tax.Domain.Enums;

namespace Tooba.Tax.Domain.Policies;

/// <summary>Capture/verify the existing net-goods Tax result without selecting a new rule
/// or revaluing a historical order. No jurisdiction law, tax adjustment decision or authority.</summary>
public static class TaxPaidLineEvidencePolicy
{
    /// <summary>Version of the existing single net-line calculation, not D02 policy approval.</summary>
    public const string CalculationVersion = "tooba.tax.net-paid-line.v1";

    /// <summary>Checks exact server-owned line identity, basis and supported monetary precision.</summary>
    public static bool ValidRequest(TaxPaidLineEvidenceRequest? basis) =>
        basis is not null && ValidFrozenBasis(basis) && FinancialRounder.MoneyPlaces(basis.Currency) == basis.CurrencyScale;

    private static bool ValidFrozenBasis(TaxPaidLineEvidenceRequest? b) =>
        b is not null && b.CartId != Guid.Empty && b.CartVersion > 0 && b.CartLineId != Guid.Empty
        && b.OfferId != Guid.Empty && b.PriceId != Guid.Empty && b.SellerPartyId != Guid.Empty
        && Text(b.Jurisdiction) && b.Jurisdiction.Length <= 64 && Text(b.Market) && b.Market.Length <= 16
        && b.Currency is { Length: 3 } && b.Currency.All(c => c is >= 'A' and <= 'Z')
        && b.CurrencyScale is 0 or 2 && b.OriginalMinor >= 0
        && b.DiscountMinor >= 0 && b.DiscountMinor <= b.OriginalMinor
        && b.NetMinor == b.OriginalMinor - b.DiscountMinor && Utc(b.At)
        && Enum.IsDefined(b.RoundingMode);

    internal static bool ValidScope(TaxEvidenceScope? scope) =>
        scope is not null && Text(scope.DeploymentId)
        && (scope.Edition == ToobaEdition.Marketplace && scope.TenantId is null
            || scope.Edition == ToobaEdition.SingleStore && Text(scope.TenantId));

    /// <summary>Freezes one actual Tax calculator result and its very same selected active
    /// rule. Never refetch the rule by ID after calculation. Legacy success without the
    /// selected version is not sufficient to produce evidence.</summary>
    public static TaxPaidLineEvidence? Capture(TaxPaidLineEvidenceRequest basis, TaxEvidenceScope scope,
        TaxRule rule, TaxCalculationResult result)
    {
        if (!ValidRequest(basis) || !ValidScope(scope) || rule is null || result is null
            || rule.Status != TaxRuleStatus.Active || !Enum.IsDefined(rule.OverridePolicy)) return null;
        var frozen = FreezeRule(rule);
        if (frozen is null) return null;
        var outcome = frozen.Outcome;
        if (!ValidRule(frozen, basis) || result.Outcome != outcome || result.RuleId != rule.RuleId
            || result.CategoryId != rule.CategoryId || result.CalculatedAt != basis.At || result.Currency != basis.Currency
            || result.TaxRate != frozen.ConfiguredRate) return null; // no trusted manual override in this path
        try
        {
            if (!TryMinor(result.TaxExclusiveAmount, basis.CurrencyScale, out var net) || net != basis.NetMinor
                || !TryMinor(result.TaxAmount, basis.CurrencyScale, out var tax)
                || !TryMinor(result.TaxInclusiveAmount, basis.CurrencyScale, out var inclusive)
                || !ValidAmounts(basis, frozen, tax, inclusive)) return null;
            var ruleFingerprint = RuleHash(scope, frozen);
            var evidence = new TaxPaidLineEvidence(1, CalculationVersion, scope, basis, frozen, ruleFingerprint,
                tax, inclusive, "");
            return evidence with { EvidenceFingerprint = EvidenceHash(evidence) };
        }
        catch (OverflowException) { return null; }
    }

    internal static TaxFrozenRuleEvidence? FreezeRule(TaxRule rule)
    {
        if (rule is null || rule.Status != TaxRuleStatus.Active || !Enum.IsDefined(rule.OverridePolicy)) return null;
        var outcome = rule.Kind switch
        {
            TaxRuleKind.Percentage => TaxOutcome.Taxable,
            TaxRuleKind.Exempt => TaxOutcome.Exempt,
            TaxRuleKind.ZeroRated => TaxOutcome.ZeroRated,
            _ => TaxOutcome.CalculationError
        };
        return new TaxFrozenRuleEvidence(rule.RuleId, rule.CategoryId, rule.Jurisdiction, rule.Market,
            outcome, rule.Rate, rule.EffectiveFrom, rule.EffectiveTo, rule.Specificity,
            rule.OverridePolicy == TaxOverridePolicy.TrustedInternal, rule.CreatedAt, rule.UpdatedAt);
    }

    /// <summary>Verifies original persisted bytes against an independently retained expected
    /// evidence fingerprint. The hash is an integrity binding, not a signature. The Order/Tax
    /// owners must authorize the original read; a consumer must not generate the expected digest
    /// from the object it is attempting to trust. No current rule, rate, clock or currency lookup.</summary>
    public static bool VerifyFrozen(TaxPaidLineEvidence? evidence, string? expectedFingerprint)
    {
        if (evidence is not { SchemaVersion: 1 } || evidence.CalculationVersion != CalculationVersion
            || !Fingerprint(expectedFingerprint) || evidence.EvidenceFingerprint != expectedFingerprint
            || !ValidScope(evidence.Scope) || !ValidFrozenBasis(evidence.Basis)
            || !ValidRule(evidence.Rule, evidence.Basis) || !Fingerprint(evidence.RuleFingerprint)) return false;
        try
        {
            return evidence.RuleFingerprint == RuleHash(evidence.Scope, evidence.Rule)
                && evidence.EvidenceFingerprint == EvidenceHash(evidence)
                && ValidAmounts(evidence.Basis, evidence.Rule, evidence.TaxMinor, evidence.InclusiveMinor);
        }
        catch (OverflowException) { return false; }
    }

    /// <summary>Only a conservation guard for an independently authorized historical adjustment.
    /// Does NOT select a partial-refund rounding policy, allocate tax, or approve a money movement.
    /// Prior amounts must come from the actual durable cumulative effect, including pending money.
    /// Original frozen consideration and tax are distinct ceilings; no current-rate calculation.</summary>
    public static bool WithinHistoricalBounds(TaxPaidLineEvidence? original, string? expectedFingerprint,
        long previousBasisMinor, long previousTaxMinor, long proposedBasisMinor, long proposedTaxMinor)
    {
        if (original is null || !VerifyFrozen(original, expectedFingerprint) || previousBasisMinor < 0 || previousTaxMinor < 0
            || proposedBasisMinor < 0 || proposedTaxMinor < 0) return false;
        return previousBasisMinor <= original.Basis.NetMinor && previousTaxMinor <= original.TaxMinor
            && proposedBasisMinor <= original.Basis.NetMinor - previousBasisMinor
            && proposedTaxMinor <= original.TaxMinor - previousTaxMinor;
    }

    private static bool ValidRule(TaxFrozenRuleEvidence? rule, TaxPaidLineEvidenceRequest basis) =>
        ValidRule(rule, basis.Jurisdiction, basis.Market, basis.At);

    internal static bool ValidRule(TaxFrozenRuleEvidence? rule, string jurisdiction, string market, DateTimeOffset at) =>
        rule is not null && rule.RuleId != Guid.Empty && rule.CategoryId != Guid.Empty
        && rule.Jurisdiction == jurisdiction && rule.Market == market
        && Utc(rule.EffectiveFrom) && rule.EffectiveFrom <= at
        && (rule.EffectiveTo is null || Utc(rule.EffectiveTo.Value) && at < rule.EffectiveTo.Value
            && rule.EffectiveFrom < rule.EffectiveTo.Value)
        && Utc(rule.CreatedAt) && Utc(rule.UpdatedAt) && rule.CreatedAt <= rule.UpdatedAt
        // Current config is not historical rule storage. A newer mutable row
        // cannot produce evidence for an earlier acceptance instant.
        && rule.UpdatedAt <= at
        && (rule.Outcome switch
        {
            TaxOutcome.Taxable => rule.ConfiguredRate is >= 0m and <= 1m,
            TaxOutcome.Exempt or TaxOutcome.ZeroRated => rule.ConfiguredRate == 0m,
            _ => false
        });

    private static bool ValidAmounts(TaxPaidLineEvidenceRequest basis, TaxFrozenRuleEvidence rule, long tax, long inclusive) =>
        ValidAmounts(basis.NetMinor, basis.CurrencyScale, basis.RoundingMode, rule, tax, inclusive);

    internal static bool ValidAmounts(long basisMinor, int scale, QuantityRoundingMode rounding,
        TaxFrozenRuleEvidence rule, long tax, long inclusive)
    {
        if (basisMinor < 0 || tax < 0 || inclusive != checked(basisMinor + tax)) return false;
        if (rule.Outcome is TaxOutcome.Exempt or TaxOutcome.ZeroRated) return tax == 0;
        // Reconcile the original result with the same central rounding function and
        // the FROZEN rate/scale; never create a new result or query live Tax.
        var factor = Factor(scale);
        var rounded = FinancialRounder.Round(basisMinor / factor * rule.ConfiguredRate,
            scale, rounding);
        return TryMinor(rounded, scale, out var minor) && minor == tax;
    }

    internal static decimal Factor(int scale) => scale == 0 ? 1m : 100m;

    internal static bool TryMinor(decimal value, int scale, out long minor)
    {
        minor = 0;
        if (value < 0 || scale is not (0 or 2)) return false;
        var scaled = checked(value * Factor(scale));
        if (scaled > long.MaxValue || scaled != decimal.Truncate(scaled)) return false;
        minor = (long)scaled;
        return true;
    }

    internal static bool Text(string? value) => value is { Length: > 0 and <= 256 }
        && value == value.Trim() && !value.Any(char.IsControl);
    internal static bool Utc(DateTimeOffset time) => time != default && time.Offset == TimeSpan.Zero;
    internal static bool Fingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    // Explicit versioned field sequence; do not hash mutable CLR/EF entities or
    // culture-dependent decimal formatting. Purpose separation makes a rule hash
    // unusable as the complete line-evidence hash.
    internal static string RuleHash(TaxEvidenceScope scope, TaxFrozenRuleEvidence r) => Hash(new
    {
        Purpose = "tooba.tax.frozen-rule.v1", scope.DeploymentId, Edition = (int)scope.Edition, scope.TenantId,
        Rule = r.RuleId.ToString("N"), Category = r.CategoryId.ToString("N"), r.Jurisdiction, r.Market,
        Outcome = (int)r.Outcome, Rate = r.ConfiguredRate.ToString("G29", CultureInfo.InvariantCulture),
        EffectiveFrom = r.EffectiveFrom.UtcTicks, EffectiveTo = r.EffectiveTo?.UtcTicks,
        r.Specificity, r.TrustedOverrideEnabled, CreatedAt = r.CreatedAt.UtcTicks, UpdatedAt = r.UpdatedAt.UtcTicks
    });

    private static string EvidenceHash(TaxPaidLineEvidence e) => Hash(new
    {
        Purpose = "tooba.tax.paid-line-evidence.v1", e.SchemaVersion, e.CalculationVersion,
        e.Scope.DeploymentId, Edition = (int)e.Scope.Edition, e.Scope.TenantId,
        Cart = e.Basis.CartId.ToString("N"), e.Basis.CartVersion, Line = e.Basis.CartLineId.ToString("N"),
        Offer = e.Basis.OfferId.ToString("N"), Price = e.Basis.PriceId.ToString("N"), Seller = e.Basis.SellerPartyId.ToString("N"),
        e.Basis.Jurisdiction, e.Basis.Market, e.Basis.Currency, e.Basis.CurrencyScale, e.Basis.OriginalMinor,
        e.Basis.DiscountMinor, e.Basis.NetMinor, At = e.Basis.At.UtcTicks, Rounding = (int)e.Basis.RoundingMode,
        e.RuleFingerprint, e.TaxMinor, e.InclusiveMinor
    });

    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value))).ToLowerInvariant();
}
