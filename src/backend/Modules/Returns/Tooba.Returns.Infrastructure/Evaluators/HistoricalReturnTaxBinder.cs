using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Returns.Domain.ValueObjects;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Returns.Infrastructure.Evaluators;

/// <summary>Bind the Tax owner's original seller projection to H2 and the exact original Payment destination.
/// Tax is never inferred from a rate, current policy, or gift value.</summary>
public static class HistoricalReturnTaxBinder
{
    /// <summary>Exact original context and independent full-proof reference; scope must match the authorized H2 read.</summary>
    public static bool Matches(HistoricalReturnBasis basis, TaxHistoricalReturnEvidence? proof)
    {
        var h = basis.History;
        var s = basis.Seller;
        return basis.Status == HistoricalReturnBasisStatus.Verified && h is not null && s is not null && proof is not null &&
            proof.Binding == new TaxHistoricalReturnEvidenceLookup(h.CheckoutId, s.SellerOrderId, s.SellerPartyId, h.SnapshotFingerprint) &&
            proof.Scope is not null && proof.Scope.DeploymentId == h.Scope.DeploymentId &&
            string.Equals(proof.Scope.Edition.ToString(), h.Scope.Edition, StringComparison.OrdinalIgnoreCase) &&
            proof.Scope.TenantId == h.Scope.TenantId && proof.StoreId == h.Scope.StoreId && proof.CartId == h.CartId &&
            proof.CartVersion == h.CartVersion && proof.PayableFingerprint == h.PayableFingerprint &&
            proof.AcceptedAt == h.AcceptedAt && proof.Market == h.Scope.Market && proof.Currency == h.Currency &&
            proof.CurrencyScale == h.CurrencyScale && proof.PolicyId != Guid.Empty && proof.PolicyVersion > 0 &&
            !string.IsNullOrWhiteSpace(proof.PolicyFingerprint) && !string.IsNullOrWhiteSpace(proof.OriginalEvidenceFingerprint) &&
            proof.Rows is { Count: > 0 and <= 4096 } &&
            proof.Rows.Select(x => (x.Kind, x.SubjectId, x.OfferId)).Distinct().Count() == proof.Rows.Count;
    }

    /// <summary>Only a single actual paid allocation for the independently classified paid line Tax destination is supported.
    /// Multiple split Payment allocations need a separately approved distribution rather than a guessed apportionment.</summary>
    public static HistoricalReturnTaxPlan? BindLine(HistoricalReturnBasis basis, HistoricalReturnPolicy policy,
        OrderHistoricalFinancialLine line)
    {
        var tax = line.Taxes.Where(x => x.TaxMinor > 0).ToArray();
        if (tax.Length == 0) return null;
        var proof = basis.OriginalTax;
        if (policy.BuyerTax != HistoricalBuyerTaxTreatment.IncludeVerifiedOriginal ||
            !Matches(basis, proof) || proof is null || tax.Length != 1 || line.Taxes.Count != 1 ||
            line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.PaidBundle) ||
            line.CartLineId is not Guid cart || line.NetMinor <= 0 || tax[0].TaxExclusiveMinor != line.NetMinor)
            throw new ArgumentException("returns.history.tax_authority");
        var original = tax[0];
        var row = proof.Rows.SingleOrDefault(x => x.Kind == TaxCheckoutSliceKind.PaidLine &&
            x.SubjectId == cart && x.OfferId == line.OfferId);
        var policyRef = $"tax-d02:{proof.PolicyId:N}:{proof.PolicyVersion}:{proof.PolicyFingerprint}";
        if (row is null || row.RuleId != original.RuleId || row.RuleFingerprint != original.RuleVersion ||
            row.Outcome != original.Outcome || row.TaxableBasisMinor != original.TaxExclusiveMinor ||
            row.TaxMinor != original.TaxMinor || original.PolicyReference != policyRef)
            throw new ArgumentException("returns.history.tax_binding");
        var slices = basis.PaidSeller!.Slices.Where(x => x.TaxSliceId == original.TaxSliceId).ToArray();
        if (slices.Length != 1 || slices[0].PaidMinor != original.TaxMinor ||
            slices[0].OrderLineId is Guid ownerLine && ownerLine != line.OrderLineId ||
            slices[0].OrderShippingGroupId is not null || slices[0].OtherChargeId is not null)
            throw new ArgumentException("returns.history.tax_payment");
        var rule = proof.Adjustment switch
        {
            TaxHistoricalAdjustmentMode.FullOnly => HistoricalTaxAdjustmentRule.FullOnly,
            TaxHistoricalAdjustmentMode.CumulativeProportional => proof.Rounding switch
            {
                QuantityRoundingMode.Floor => HistoricalTaxAdjustmentRule.Floor,
                QuantityRoundingMode.Ceiling => HistoricalTaxAdjustmentRule.Ceiling,
                QuantityRoundingMode.Nearest => HistoricalTaxAdjustmentRule.Nearest,
                _ => HistoricalTaxAdjustmentRule.Unknown,
            },
            _ => HistoricalTaxAdjustmentRule.Unknown,
        };
        if (rule == HistoricalTaxAdjustmentRule.Unknown) throw new ArgumentException("returns.history.tax_rule");
        return new(original.TaxSliceId, slices[0].AllocationId, row.TaxableBasisMinor, row.TaxMinor, rule,
            proof.OriginalEvidenceFingerprint, policyRef, row.RuleFingerprint);
    }

    /// <summary>Exact full original group Tax entitlement. Since the whole group only is eligible, a historical
    /// cumulative policy consumes the exact original tax, and no per-member tax distribution is invented.</summary>
    public static HistoricalReturnTaxPlan? BindGroup(HistoricalReturnBasis basis, HistoricalReturnPolicy policy,
        OrderHistoricalShippingCharge group)
    {
        var taxes = group.Taxes.Where(x => x.TaxMinor > 0).ToArray();
        if (taxes.Length == 0) return null;
        var proof = basis.OriginalTax;
        if (policy.BuyerTax != HistoricalBuyerTaxTreatment.IncludeVerifiedOriginal ||
            !Matches(basis, proof) || proof is null || taxes.Length != 1 || group.Taxes.Count != 1 ||
            group.NetMinor <= 0 || taxes[0].TaxExclusiveMinor != group.NetMinor ||
            proof.Adjustment is not (TaxHistoricalAdjustmentMode.FullOnly or TaxHistoricalAdjustmentMode.CumulativeProportional))
            throw new ArgumentException("returns.history.group_tax");
        var tax = taxes[0];
        var row = proof.Rows.SingleOrDefault(x => x.Kind == TaxCheckoutSliceKind.ShipmentGroup &&
            x.SubjectId == group.SourceShippingGroupId && x.OfferId is null);
        var policyRef = $"tax-d02:{proof.PolicyId:N}:{proof.PolicyVersion}:{proof.PolicyFingerprint}";
        if (row is null || row.RuleId != tax.RuleId || row.RuleFingerprint != tax.RuleVersion ||
            row.Outcome != tax.Outcome || row.TaxableBasisMinor != tax.TaxExclusiveMinor ||
            row.TaxMinor != tax.TaxMinor || tax.PolicyReference != policyRef)
            throw new ArgumentException("returns.history.group_tax_binding");
        var slices = basis.PaidSeller!.Slices.Where(x => x.TaxSliceId == tax.TaxSliceId).ToArray();
        if (slices.Length != 1 || slices[0].PaidMinor != tax.TaxMinor ||
            slices[0].OrderShippingGroupId is Guid groupId && groupId != group.OrderShippingGroupId ||
            slices[0].OrderLineId is not null || slices[0].OtherChargeId is not null)
            throw new ArgumentException("returns.history.group_tax_payment");
        return new(tax.TaxSliceId, slices[0].AllocationId, row.TaxableBasisMinor, row.TaxMinor,
            HistoricalTaxAdjustmentRule.FullOnly, proof.OriginalEvidenceFingerprint, policyRef, row.RuleFingerprint);
    }
}
