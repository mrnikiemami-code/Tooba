using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Independent all-gifts and reached-tier gift intents over the exact S12 paid scope.
/// Neither the effective owner facts nor the calculation authorize delivery or funding.</summary>
public static class CampaignRewardGiftPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
    { "GATE-COMPOSITION-CONFLICT", "GATE-GIFT-SUPPLY-VALUATION-CONTRACT" });
    private sealed record Wanted(GiftRowInput Row, Guid? TierId, long? CountCap = null);
    private sealed record Verified(Wanted Wanted, CampaignRewardEffectiveGift Binding,
        CampaignRewardGiftCommitment Effective, CampaignRewardGiftSupply Supply);
    private sealed record Demand(CampaignRewardSupplyComponent Source, decimal Quantity);

    public static bool Supports(BenefitInput b) =>
        b.Form == "single" && b.Family is ("gift_product" or "gift_bundle")
        || b.Form == CampaignContractRules.Tiered && b.Tiers.Any(t => t.Gifts.Count > 0);

    public static IReadOnlyList<CampaignRewardGiftProposal> CalculateIndependent(CampaignRewardSnapshotTerms terms,
        CampaignRewardCandidateFacts facts, IReadOnlyCollection<Guid> matchedIds,
        IReadOnlyList<CampaignRewardTierProposal> tiers, bool marketplace, string market, int channel)
    {
        var benefits = terms.Document.Benefits.Where(Supports).OrderBy(b => b.BenefitId).ToArray();
        if (benefits.Length == 0) return [];
        CampaignRewardGoodsScope? scope = null;
        if (facts.PaidMoneyBasis is { } basis)
            CampaignRewardGoodsScope.TryCreate(basis, matchedIds, terms.SellerPartyId, null, out scope);
        var original = terms.Gifts.ToLookup(g => (g.BenefitId, g.GiftItemId, g.TierGiftId));
        var bindings = (facts.Gifts ?? []).ToLookup(g => (g.Original.BenefitId, g.Original.GiftItemId, g.Original.TierGiftId));
        var supply = (facts.GiftSupply ?? []).ToLookup(g => g.EffectiveCommitmentId);
        var plans = terms.Document.FundingPlans.ToLookup(p => (p.PlanScope, p.BenefitId));
        var tierProposals = tiers.ToLookup(t => t.BenefitId);
        var partners = (facts.EligiblePartnerIds ?? []).ToHashSet();
        var result = new List<CampaignRewardGiftProposal>();
        foreach (var b in benefits)
        {
            if (scope is null || scope.Currency.Code != terms.Document.Currency || scope.Currency.Scale != terms.CurrencyScale
                || facts.CurrencyScale != terms.CurrencyScale || facts.RoundingMode is null)
            { result.Add(Fail(b.BenefitId, "GIFT_PAID_SCOPE_UNPROVED")); continue; }
            var overrides = plans[("benefit_override", b.BenefitId)].ToArray();
            var defaults = plans[("campaign_default", null)].ToArray();
            FundingPlanInput? plan = defaults.Length == 1 && overrides.Length <= 1
                ? overrides.SingleOrDefault() ?? defaults[0] : null;
            result.Add(Calculate(b, terms, scope, matchedIds, facts, tierProposals[b.BenefitId].ToArray(),
                original, bindings, supply, plan, partners, marketplace, market, channel));
        }
        return result.AsReadOnly();
    }

    private static CampaignRewardGiftProposal Calculate(BenefitInput b, CampaignRewardSnapshotTerms terms,
        CampaignRewardGoodsScope scope, IReadOnlyCollection<Guid> matchedIds, CampaignRewardCandidateFacts facts,
        CampaignRewardTierProposal[] tiers,
        ILookup<(Guid, Guid?, Guid?), CampaignRewardGiftCommitment> originals,
        ILookup<(Guid, Guid?, Guid?), CampaignRewardEffectiveGift> bindings,
        ILookup<Guid, CampaignRewardGiftSupply> supplies, FundingPlanInput? plan, IReadOnlySet<Guid> partners,
        bool marketplace, string market, int channel)
    {
        var id = b.BenefitId;
        if (id == Guid.Empty) return Fail(id, "GIFT_TERMS_INVALID", CampaignRewardGoodsStatus.Invalid);
        long? countCap = null;
        long? repeats = null;
        var wanted = new List<Wanted>();
        if (b.Form == CampaignContractRules.Tiered)
        {
            if (tiers.Length != 1 || tiers[0].Calculation is not { } t || t.Tier.BenefitId != id
                || t.Currency != terms.Document.Currency || t.CurrencyScale != terms.CurrencyScale
                || !t.Lines.Select(l => l.LineId).ToHashSet().SetEquals(matchedIds))
                return Fail(id, "GIFT_TIER_CONTEXT_UNPROVED");
            var source = b.Tiers.ToDictionary(x => x.TierId);
            foreach (var reached in t.Tier.ReachedTiers)
            {
                if (!source.TryGetValue(reached.TierId, out var tier)) return Fail(id, "GIFT_TIER_CONTEXT_UNPROVED");
                var rows = tier.Gifts.ToDictionary(g => g.RowId);
                if (reached.GiftIntents.Count != rows.Count) return Fail(id, "GIFT_TIER_CONTEXT_UNPROVED");
                foreach (var intent in reached.GiftIntents)
                {
                    if (!rows.Remove(intent.RowId, out var row) || intent.Quantity != row.Quantity || intent.Kind != row.RowKind
                        || intent.Blocker is not null || intent.ProposedQuantity is not decimal qty
                        || qty != 0 && qty != row.Quantity)
                        return Fail(id, "GIFT_TIER_CONTEXT_UNPROVED");
                    if (qty > 0) wanted.Add(new(row, reached.TierId, intent.CountCap));
                }
            }
        }
        else
        {
            if (b.GiftItems is not { Count: >= 1 and <= 20 } || b.Family == "gift_bundle" && b.GiftItems.Any(g => g.RowKind != "bundle")
                || b.ReceiptMode is not ("once" or "repeating") || b.ChooseCount is not null
                || b.ReceiptMode == "once" && (b.RepeatStep is not null || b.RepeatCap is not null)
                || b.ReceiptMode == "repeating" && (b.RepeatStep is not decimal step
                    || !CampaignQuantity.IsExactAtAnyScale(step, 6) || b.RepeatCap is < 1)
                || b.Caps.Count > 1 || b.Caps.Any(c => c.BenefitId != id || c.Unit != "count"
                    || !CampaignContractRules.IsValidBenefitCapShape(c)))
                return Fail(id, "GIFT_TERMS_INVALID", CampaignRewardGoodsStatus.Invalid);
            countCap = b.Caps.SingleOrDefault()?.CapAmount;
            repeats = 1;
            if (b.ReceiptMode == "repeating")
            {
                if (!scope.HasComparableUnits(allowBundles: true)) return Fail(id, "GIFT_REPEAT_UNIT_UNPROVED");
                decimal total = 0;
                try
                {
                    foreach (var g in scope.Groups)
                    {
                        if (!CampaignRewardMath.TryQuantityFactor(g.Paid.Key.QuantityPrecision, out var factor))
                            return Fail(id, "GIFT_REPEAT_UNIT_UNPROVED");
                        total = checked(total + (decimal)g.Paid.ScaledQuantity / factor);
                    }
                }
                catch (OverflowException) { return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid); }
                if (scope.Groups.All(g => g.Paid.Key.Bundle is not null)
                    && b.RepeatStep!.Value != decimal.Truncate(b.RepeatStep.Value))
                    return Fail(id, "GIFT_REPEAT_UNIT_UNPROVED");
                if (!TryFloor(total, b.RepeatStep!.Value, out var count))
                    return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid);
                repeats = b.RepeatCap is int cap ? Math.Min(count, cap) : count;
            }
            if (countCap == 0) repeats = 0;
            if (repeats > 0) wanted.AddRange(b.GiftItems.Select(g => new Wanted(g, null)));
        }
        var tierGates = b.Form == CampaignContractRules.Tiered ? tiers[0].ExecutionGates : null;
        if (wanted.Count == 0) return Finish(b, terms, matchedIds, repeats, countCap, 0, [], [], tierGates);
        if (wanted.Select(w => w.Row.RowId).Distinct().Count() != wanted.Count || facts.PaidOfferDemand is null)
            return Fail(id, "GIFT_OWNER_FACTS_UNPROVED");

        var verified = new List<Verified>(wanted.Count);
        foreach (var w in wanted.OrderBy(w => w.Row.RowId))
        {
            var key = (id, w.TierId is null ? (Guid?)w.Row.RowId : null, w.TierId is null ? null : (Guid?)w.Row.RowId);
            var o = originals[key].ToArray();
            var binding = bindings[key].ToArray();
            if (o.Length != 1 || binding.Length != 1 || !CampaignRewardGiftEconomics.TryVerify(terms, b, w.Row,
                    w.TierId.HasValue, o[0], binding[0], plan, partners, marketplace, market, channel, out var effective))
                return Fail(id, "GIFT_COMMITMENT_UNPROVED");
            if (w.CountCap is > 0 && binding[0].AgreementId is not null
                && (binding[0].Original.RowKind != effective!.RowKind
                    || effective.RowKind == "offer" && binding[0].Original.ReferenceOfferId != effective.ReferenceOfferId))
                return Fail(id, "GIFT_CAP_UNIT_AMBIGUOUS");
            var proof = supplies[effective!.CommitmentId].ToArray();
            if (proof.Length != 1 || !ValidSupply(effective, proof[0], facts.RoundingMode!.Value))
                return Fail(id, "GIFT_SUPPLY_FACTS_UNPROVED");
            verified.Add(new(w, binding[0], effective, proof[0]));
        }
        if (verified.Select(v => v.Effective.CommitmentId).Distinct().Count() != verified.Count)
            return Fail(id, "GIFT_COMMITMENT_UNPROVED");
        // The direct count cap is a natural-unit cap over the full set, NOT a number of sets.
        if (countCap is long limit && repeats is long n)
        {
            bool allPacks = verified.All(v => v.Effective.RowKind == "bundle");
            bool sameOfferUom = verified.All(v => v.Effective.RowKind == "offer")
                && verified.Select(v => v.Supply.Components[0].Quantity.UnitOfMeasureId).Distinct().Count() == 1;
            if (!(allPacks || sameOfferUom) || verified.Any(v => v.Binding.AgreementId is not null
                && (v.Binding.Original.RowKind != v.Effective.RowKind
                    || v.Effective.RowKind == "offer" && v.Binding.Original.ReferenceOfferId != v.Effective.ReferenceOfferId)))
                return Fail(id, "GIFT_CAP_UNIT_AMBIGUOUS");
            decimal perSet;
            try { perSet = verified.Sum(v => v.Effective.Quantity); }
            catch (OverflowException) { return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid); }
            if (!TryFloor(limit, perSet, out var allowed))
                return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid);
            repeats = Math.Min(n, allowed);
            if (repeats == 0) return Finish(b, terms, matchedIds, repeats, countCap, 0, [], [], tierGates);
        }

        var allDemand = new Dictionary<Guid, Demand>();
        var award = new List<CampaignRewardGiftAwardRow>();
        long totalCost = 0;
        foreach (var v in verified)
        {
            var e = v.Effective;
            decimal qty;
            try { qty = checked(e.Quantity * (repeats ?? 1)); }
            catch (OverflowException) { return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid); }
            if (!CampaignQuantity.IsExactAtAnyScale(qty, e.RowKind == "bundle" ? 0 : 6)
                || !CampaignRewardGiftEconomics.TryValue(e, qty, out var cost, out var shares)
                || !CampaignRewardMath.TryAddMinor(totalCost, cost, out var nextCost))
                return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid);
            totalCost = nextCost;
            var components = new List<CampaignRewardGiftAwardComponent>();
            foreach (var c in v.Supply.Components.OrderBy(c => c.Offer.OfferId))
            {
                try
                {
                    var needed = checked(qty * c.UnitsPerGift);
                    if (!CampaignRewardMath.TryQuantity(needed, c.Quantity.DecimalPlaces, c.Quantity.Step, false, false, out _))
                        return Fail(id, "GIFT_QUANTITY_UNPROVED");
                    var sum = needed;
                    if (allDemand.TryGetValue(c.Offer.OfferId, out var old))
                    {
                        // Reuse the exact same owner/stock/UOM context; different gift rows may have different coefficients.
                        if (old.Source.Offer != c.Offer || old.Source.Quantity != c.Quantity
                            || old.Source.FulfillmentResponsibility != c.FulfillmentResponsibility
                            || old.Source.FulfillmentShippingTypeId != c.FulfillmentShippingTypeId
                            || old.Source.PhysicalWeightGrams != c.PhysicalWeightGrams)
                            return Fail(id, "GIFT_SUPPLY_FACTS_UNPROVED");
                        sum = checked(old.Quantity + needed);
                    }
                    if (!CampaignRewardMath.TryQuantity(sum, c.Quantity.DecimalPlaces, c.Quantity.Step, false, false, out _))
                        return Fail(id, "GIFT_QUANTITY_UNPROVED");
                    allDemand[c.Offer.OfferId] = new(c, sum);
                    components.Add(new(c.Offer.OfferId, c.Offer.VariantId, c.Offer.SellerId, c.UnitsPerGift, needed, c.Quantity));
                }
                catch (OverflowException) { return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid); }
            }
            award.Add(new(v.Wanted.Row.RowId, v.Wanted.TierId, v.Binding.Original.CommitmentId, e.CommitmentId,
                v.Binding.SupplierRequestId, v.Binding.AgreementId, v.Binding.AgreementFingerprint, v.Binding.ProposalVersion,
                e.SupplierPartyId, e.PlanId, e.Authority, e.RowKind, e.ReferenceOfferId, e.BundleId, e.BundleRevision,
                v.Supply.CompositionFingerprint, e.PriceId, e.Quantity, qty, e.UnitPriceMinor, e.TotalMinor, cost,
                shares, components.AsReadOnly()));
        }
        // Any shortage blocks the entire all-gifts/reached-tier intent. Do not lower n, substitute
        // a gift, subtract its value from payable or double-count already purchased bundle components.
        var demand = new List<CampaignRewardGiftDemand>(allDemand.Count);
        foreach (var (offerId, d) in allDemand.OrderBy(p => p.Key))
        {
            var c = d.Source;
            var paid = facts.PaidOfferDemand.GetValueOrDefault(offerId);
            if (!CampaignRewardMath.TryQuantity(paid, c.Quantity.DecimalPlaces, c.Quantity.Step, false, true, out _)
                || c.Offer.AvailableQuantity is not decimal available || available < 0)
                return Fail(id, "GIFT_SUPPLY_FACTS_UNPROVED");
            try { if (checked(paid + d.Quantity) > available) return Fail(id, "GIFT_UNAVAILABLE"); }
            catch (OverflowException) { return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid); }
            demand.Add(new(offerId, c.Offer.VariantId, c.Offer.SellerId, paid, d.Quantity, available));
        }
        return Finish(b, terms, matchedIds, repeats, countCap, totalCost, award.AsReadOnly(), demand.AsReadOnly(), tierGates);
    }

    private static bool ValidSupply(CampaignRewardGiftCommitment gift, CampaignRewardGiftSupply proof,
        QuantityRoundingMode rounding)
    {
        if (proof.Blocker is not null || proof.EffectiveCommitmentId != gift.CommitmentId
            || proof.BundleId != gift.BundleId || proof.BundleRevision != gift.BundleRevision
            || proof.Components is not { Count: > 0 } || proof.Components.Any(c => c is null)
            || proof.Components.Select(c => c.Offer.OfferId).Distinct().Count() != proof.Components.Count)
            return false;
        if (gift.RowKind == "offer")
        {
            if (proof.CompositionFingerprint is not null || proof.Components.Count != 1
                || proof.Components[0].Offer.OfferId != gift.ReferenceOfferId || proof.Components[0].UnitsPerGift != 1)
                return false;
        }
        else if (proof.CompositionFingerprint is not { Length: 64 }
            || proof.CompositionFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            || !proof.Components.Any(c => c.Offer.OfferId == gift.ReferenceOfferId)) return false;
        try
        {
            return proof.Components.All(c => c.Offer.OfferId != Guid.Empty && c.Offer.VariantId != Guid.Empty
                && c.Offer.SellerId == gift.SupplierPartyId && c.Offer.GiftEligible && c.Offer.AvailableQuantity is >= 0
                && c.Quantity.UnitOfMeasureId != Guid.Empty && c.Quantity.RoundingMode == rounding
                && c.FulfillmentResponsibility is ("Seller" or "Platform") && c.FulfillmentShippingTypeId is Guid type
                && type != Guid.Empty && c.PhysicalWeightGrams is > 0
                && c.UnitsPerGift > 0 && (gift.RowKind != "bundle"
                    || CampaignRewardMath.TryQuantity(c.UnitsPerGift, c.Quantity.DecimalPlaces, c.Quantity.Step, false, false, out _))
                && CampaignRewardMath.TryQuantity(gift.Quantity * c.UnitsPerGift, c.Quantity.DecimalPlaces,
                    c.Quantity.Step, false, false, out _))
            && proof.Components.Select(c => (c.FulfillmentResponsibility, c.FulfillmentShippingTypeId)).Distinct().Count() == 1;
        }
        catch (OverflowException) { return false; }
    }

    private static bool TryFloor(decimal value, decimal step, out long count)
    {
        count = 0;
        if (value < 0 || step <= 0) return false;
        try
        {
            var n = (value - value % step) / step;
            if (n != decimal.Truncate(n) || n > CampaignRewardMath.MaximumMinor) return false;
            count = (long)n;
            return true;
        }
        catch (OverflowException) { return false; }
    }

    private static CampaignRewardGiftProposal Finish(BenefitInput b, CampaignRewardSnapshotTerms terms,
        IReadOnlyCollection<Guid> matchedIds, long? repeats, long? cap, long value,
        IReadOnlyList<CampaignRewardGiftAwardRow> rows, IReadOnlyList<CampaignRewardGiftDemand> demand,
        IReadOnlyList<string>? tierGates = null)
    {
        var gates = new SortedSet<string>(Gates, StringComparer.Ordinal);
        if (tierGates is not null) gates.UnionWith(tierGates);
        if (rows.Any(r => r.RowKind == "bundle")) gates.Add("GATE-BUNDLE-CATALOG-CONTRACT");
        if (b.ReceiptMode == "repeating") gates.Add("GATE-GIFT-REPEAT-SCOPE-PROOF");
        return new(b.BenefitId, rows.Count != 0 ? CampaignRewardGoodsStatus.Calculated : CampaignRewardGoodsStatus.NoAward,
            rows.Count != 0 ? "GIFT_PROPOSAL" : "GIFT_NO_COMPLETE_AWARD",
            new(terms.RevisionId, terms.TermsFingerprint, terms.Document.Currency, terms.CurrencyScale,
                Array.AsReadOnly(matchedIds.Order().ToArray()), repeats, cap, value, rows, demand),
            Array.AsReadOnly(gates.ToArray()));
    }

    private static CampaignRewardGiftProposal Fail(Guid id, string reason,
        CampaignRewardGoodsStatus status = CampaignRewardGoodsStatus.Blocked) => new(id, status, reason, null, Gates);
}
