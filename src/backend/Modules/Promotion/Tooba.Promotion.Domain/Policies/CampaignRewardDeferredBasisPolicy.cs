using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Shared exact scope binding and selected net merchandise proof for deferred
/// families (credit, then loyalty). Does not decide compatible benefits or grant liability.</summary>
public static class CampaignRewardDeferredBasisPolicy
{
    /// <summary>تطابق دقیق دامنه مدرک و دامنه مورد انتظار را بررسی می‌کند.</summary>
    public static bool MatchesScope(CampaignRewardScopeStamp actual, CampaignRewardScopeStamp expected) =>
        actual.CartId != Guid.Empty && actual.CartId == expected.CartId
        && actual.CartVersion >= 0 && actual.CartVersion == expected.CartVersion
        && actual.CampaignId != Guid.Empty && actual.CampaignId == expected.CampaignId
        && actual.RevisionId != Guid.Empty && actual.RevisionId == expected.RevisionId
        && ValidFingerprint(actual.TermsFingerprint) && actual.TermsFingerprint == expected.TermsFingerprint
        && CampaignRewardCurrency.TryCreate(actual.Currency, actual.CurrencyScale, out _)
        && actual.Currency == expected.Currency && actual.CurrencyScale == expected.CurrencyScale
        && actual.MatchedLineIds is { Count: > 0 } && expected.MatchedLineIds is { Count: > 0 }
        && !actual.MatchedLineIds.Contains(Guid.Empty) && actual.MatchedLineIds.Count == expected.MatchedLineIds.Count
        && actual.MatchedLineIds.Distinct().Count() == actual.MatchedLineIds.Count
        && actual.MatchedLineIds.ToHashSet().SetEquals(expected.MatchedLineIds);

    internal static bool ValidFingerprint(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    internal static bool MatchesTerms(CampaignRewardScopeStamp scope, CampaignRewardSnapshotTerms terms) =>
        MatchesScope(scope, scope) && scope.CampaignId == terms.CampaignId && scope.RevisionId == terms.RevisionId
        && scope.TermsFingerprint == terms.TermsFingerprint && scope.Currency == terms.Document.Currency
        && scope.CurrencyScale == terms.CurrencyScale && terms.SellerPartyId != Guid.Empty;

    internal static bool TryMoneyCaps(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        out long? benefitCap, out long? orderCap)
    {
        benefitCap = null;
        orderCap = terms.Document.Limits?.MaxMonetaryPerOrderMinor;
        if (terms.Document.Limits is null || orderCap is long order && !CampaignRewardMath.IsMinor(order)
            || benefit.Caps is null || benefit.Caps.Count > 1) return false;
        if (benefit.Caps.Count == 1)
        {
            var cap = benefit.Caps[0];
            if (cap.BenefitId != benefit.BenefitId || cap.Unit != "money"
                || !CampaignContractRules.IsValidBenefitCapShape(cap)) return false;
            benefitCap = cap.CapAmount;
        }
        return true;
    }

    internal static bool IsSingleOnce(BenefitInput b) =>
        b.BenefitId != Guid.Empty && b.Form == "single" && b.ReceiptMode == "once"
        && b.RepeatStep is null && b.RepeatCap is null && b.TierBasis is null
        && b.TierMode is null && b.QuantityPrecision is null
        && b.PercentageBps is null && b.AmountMinor is null && b.FixedMode is null
        && b.SetPriceVariant is null && b.BundleId is null && b.BundleRevision is null
        && b.BundleCompositionMode is null && b.ChooseNCount is null && b.BundlePriceMinor is null
        && b.ChooseCount is null && b.GiftItems is { Count: 0 }
        && b.SetPriceTargets is { Count: 0 } && b.CombinationItems is { Count: 0 } && b.Tiers is { Count: 0 };

    internal static bool TryPaidScope(CampaignRewardSnapshotTerms terms, CampaignRewardScopeStamp stamp,
        CampaignRewardPaidMoneyBasis? paid, out CampaignRewardGoodsScope? scope)
    {
        scope = null;
        return MatchesTerms(stamp, terms) && paid is not null
            && paid.Currency.Code == stamp.Currency && paid.Currency.Scale == stamp.CurrencyScale
            && CampaignRewardGoodsScope.TryCreate(paid, stamp.MatchedLineIds, terms.SellerPartyId, null, out scope);
    }

    /// <summary>Reconcile actual selected direct discounts against exact owner-priced
    /// S13 paid lines. No missing line becomes a zero discount and no gross fallback.</summary>
    public static bool TryResolveNet(CampaignRewardSnapshotTerms terms, CampaignRewardScopeStamp stamp, Guid benefitId,
        CampaignRewardPaidMoneyBasis? paid, CampaignRewardSelectedNetBasis? selected, out CampaignRewardNetMerchandise? net)
    {
        net = null;
        if (selected is null || selected.Scope is null || !MatchesScope(selected.Scope, stamp)
            || selected.BenefitId != benefitId || benefitId == Guid.Empty
            || selected.SelectedPlanId == Guid.Empty || !ValidFingerprint(selected.SelectedPlanFingerprint)
            || !TryResolveNetAmounts(terms, stamp, paid, selected.Lines, out var amounts) || amounts is null) return false;
        net = new(selected.SelectedPlanId, selected.SelectedPlanFingerprint, amounts.BaseMinor, amounts.DirectDiscountMinor,
            amounts.NetMinor, amounts.Lines);
        return true;
    }

    // Invocation-local arithmetic, independent of the eventual PlanId/PlanFingerprint.
    // S14 uses these same checks before the final economic material is hashed.
    internal static bool TryResolveNetAmounts(CampaignRewardSnapshotTerms terms, CampaignRewardScopeStamp stamp,
        CampaignRewardPaidMoneyBasis? paid, IReadOnlyList<CampaignRewardSelectedNetLine>? selected,
        out CampaignRewardNetAmounts? net)
    {
        net = null;
        if (selected is null || selected.Any(l => l is null) || selected.Count != stamp.MatchedLineIds.Count
            || !TryPaidScope(terms, stamp, paid, out var scope) || scope is null) return false;
        var lookup = selected.ToLookup(l => l.LineId);
        var lines = new List<CampaignRewardNetMerchandiseLine>(selected.Count);
        foreach (var group in scope.Groups)
            foreach (var line in group.Lines)
            {
                var rows = lookup[line.Paid.LineId];
                if (rows.Count() != 1) return false;
                var row = rows.Single();
                if (row.PriceId != group.Paid.Key.Price.PriceId || row.BaseMinor != line.Paid.BaseMinor
                    || !CampaignRewardMath.TrySubtractMinor(row.BaseMinor, row.DirectDiscountMinor, out var remaining))
                    return false;
                lines.Add(new(row.LineId, group.Paid.Key.SellerId, row.PriceId, row.BaseMinor, row.DirectDiscountMinor, remaining));
            }
        if (!CampaignRewardMath.TrySumMinor(lines.Select(l => l.DirectDiscountMinor), out var discount)
            || !CampaignRewardMath.TrySumMinor(lines.Select(l => l.NetMinor), out var total)
            || !CampaignRewardMath.TrySubtractMinor(scope.OriginalBase, discount, out var expected) || expected != total)
            return false;
        net = new(scope.OriginalBase, discount, total, Array.AsReadOnly(lines.OrderBy(l => l.LineId).ToArray()));
        return true;
    }
}
