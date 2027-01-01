namespace Tooba.Returns.Domain.ValueObjects;

/// <summary>Tax owner-approved adjustment arithmetic, frozen from the original Tax evidence.</summary>
public enum HistoricalTaxAdjustmentRule
{
    /// <summary>Unknown never authorizes an adjustment.</summary>
    Unknown = 0,
    /// <summary>Only the complete original basis may be adjusted.</summary>
    FullOnly = 1,
    /// <summary>Proportional cumulative Tax target, rounded down.</summary>
    Floor = 2,
    /// <summary>Proportional cumulative Tax target, rounded up.</summary>
    Ceiling = 3,
    /// <summary>Proportional cumulative Tax target, ties up.</summary>
    Nearest = 4,
}

/// <summary>Positive original buyer tax and its actual independent payment allocation, NOT the gift's economic tax.
/// Original digest, H2 tax identity and approved D02 fingerprint are retained with the immutable case.</summary>
public sealed record HistoricalReturnTaxPlan(Guid TaxSliceId, Guid PaymentAllocationId, long OriginalBasisMinor,
    long OriginalTaxMinor, HistoricalTaxAdjustmentRule Rule, string OriginalTaxEvidenceFingerprint,
    string TaxPolicyReference, string TaxRuleFingerprint)
{
    /// <summary>Validate the original basis and references before any claim or reviewed amount is calculated.</summary>
    public void Validate(IReadOnlyList<HistoricalReturnPaidSlice> merchandise)
    {
        if (TaxSliceId == Guid.Empty || PaymentAllocationId == Guid.Empty || OriginalBasisMinor <= 0 ||
            OriginalTaxMinor <= 0 || merchandise.Sum(x => x.PaidMinor) != OriginalBasisMinor ||
            merchandise.Any(x => x.AllocationId == PaymentAllocationId) ||
            Rule is not (HistoricalTaxAdjustmentRule.FullOnly or HistoricalTaxAdjustmentRule.Floor or
                HistoricalTaxAdjustmentRule.Ceiling or HistoricalTaxAdjustmentRule.Nearest) ||
            string.IsNullOrWhiteSpace(OriginalTaxEvidenceFingerprint) || string.IsNullOrWhiteSpace(TaxPolicyReference) ||
            string.IsNullOrWhiteSpace(TaxRuleFingerprint))
            throw new ArgumentException("returns.history.tax");
    }

    /// <summary>Allocates actual tax by original cumulative NET consideration at the native interval boundaries,
    /// not by a re-evaluated tax rate or quantity times unit price. Released gaps preserve each interval's result.</summary>
    public IReadOnlyList<HistoricalReturnMoneySlice> Calculate(long originalQuantity, long step,
        IReadOnlyList<HistoricalReturnInterval> intervals, IReadOnlyList<HistoricalReturnPaidSlice> merchandise,
        HistoricalReturnResidualRule merchandiseRule)
    {
        Validate(merchandise);
        if (intervals.Count == 0) return [];
        if (Rule == HistoricalTaxAdjustmentRule.FullOnly && intervals.Sum(x => x.Length) != originalQuantity)
            throw new ArgumentException("returns.history.tax_full_only");
        return intervals.Select(i => new HistoricalReturnMoneySlice(PaymentAllocationId, i,
            Target(i.Offset + i.Length) - Target(i.Offset))).ToArray();

        long Target(long offset)
        {
            if (offset == 0) return 0;
            if (offset == originalQuantity) return OriginalTaxMinor;
            if (Rule == HistoricalTaxAdjustmentRule.FullOnly)
                throw new ArgumentException("returns.history.tax_full_only");
            // Each actual paid destination keeps its independently rounded D06 cumulative share.
            var basis = merchandise.Sum(x => HistoricalReturnAllocation.CumulativeTarget(
                originalQuantity, x.PaidMinor, offset, merchandiseRule));
            var numerator = (Int128)OriginalTaxMinor * basis;
            var quotient = numerator / OriginalBasisMinor;
            var residual = numerator % OriginalBasisMinor;
            return checked((long)(quotient + (Rule switch
            {
                HistoricalTaxAdjustmentRule.Floor => 0,
                HistoricalTaxAdjustmentRule.Ceiling => residual > 0 ? 1 : 0,
                HistoricalTaxAdjustmentRule.Nearest => 2 * residual >= OriginalBasisMinor ? 1 : 0,
                _ => throw new ArgumentException("returns.history.tax_rule")
            })));
        }
    }
}
