using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Independent all-gifts and reached-tier gift intents over the exact S12 paid scope.
/// Neither the effective owner facts nor the calculation authorize delivery or funding.</summary>
public static partial class CampaignRewardGiftPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
    { "GATE-COMPOSITION-CONFLICT", "GATE-GIFT-SUPPLY-VALUATION-CONTRACT" });
    private sealed record Wanted(GiftRowInput Row, Guid? TierId, long? CountCap = null);
    private sealed record Verified(Wanted Wanted, CampaignRewardEffectiveGift Binding,
        CampaignRewardGiftCommitment Effective, CampaignRewardGiftSupply Supply);
    private sealed record Demand(CampaignRewardSupplyComponent Source, decimal Quantity);
    private sealed record PreparedGift(Verified Verified, decimal Quantity,
        IReadOnlyList<CampaignRewardGiftAwardComponent> Components);
    private sealed record PreparedIntent(IReadOnlyList<PreparedGift> Rows, IReadOnlyList<CampaignRewardGiftDemand> Demand);

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput b) =>
        b.Form == "single" && b.Family is ("gift_product" or "gift_bundle")
        || b.Form == CampaignContractRules.Tiered && b.Tiers.Any(t => t.Gifts.Count > 0);

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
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
        var failure = SelectWanted(b, terms, scope, matchedIds, tiers, out var wanted, out var repeats, out var countCap);
        if (failure is not null) return failure;
        var tierGates = b.Form == CampaignContractRules.Tiered ? tiers[0].ExecutionGates : null;
        if (wanted.Count == 0) return Finish(b, terms, matchedIds, repeats, countCap, 0, [], [], tierGates);
        if (wanted.Select(w => w.Row.RowId).Distinct().Count() != wanted.Count || facts.PaidOfferDemand is null)
            return Fail(id, "GIFT_OWNER_FACTS_UNPROVED");

        var verified = new List<Verified>(wanted.Count);
        foreach (var w in wanted.OrderBy(w => w.Row.RowId))
        {
            if (!TryVerifyRow(b, terms, w, facts, originals, bindings, supplies, plan, partners,
                    marketplace, market, channel, out var row, out var reason))
                return Fail(id, reason);
            verified.Add(row!);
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

        if (!TryPrepareIntent(verified, repeats ?? 1, facts.PaidOfferDemand, out var prepared, out var problem))
            return Fail(id, problem, problem == "GIFT_ARITHMETIC_INVALID" ? CampaignRewardGoodsStatus.Invalid : CampaignRewardGoodsStatus.Blocked);
        if (!TryValueIntent(prepared!, out var totalCost, out var award))
            return Fail(id, "GIFT_ARITHMETIC_INVALID", CampaignRewardGoodsStatus.Invalid);
        return Finish(b, terms, matchedIds, repeats, countCap, totalCost, award, prepared!.Demand, tierGates);
    }

    // Same native intent selection used before I/O and by the final calculation.
    private static CampaignRewardGiftProposal? SelectWanted(BenefitInput b, CampaignRewardSnapshotTerms terms,
        CampaignRewardGoodsScope scope, IReadOnlyCollection<Guid> matchedIds, CampaignRewardTierProposal[] tiers,
        out List<Wanted> wanted, out long? repeats, out long? countCap)
    {
        var id = b.BenefitId;
        countCap = null;
        repeats = null;
        wanted = new List<Wanted>();
        if (id == Guid.Empty) return Fail(id, "GIFT_TERMS_INVALID", CampaignRewardGoodsStatus.Invalid);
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
        return null;
    }

    /// <summary>Only reached, positive mandatory gift rows need live supplier/supply proof.
    /// An unproved paid/tier scope is still blocked by the calculation, never assumed eligible.</summary>
    public static IReadOnlySet<Guid> RequiredMandatoryCommitments(CampaignRewardSnapshotTerms terms,
        CampaignRewardPaidMoneyBasis? basis, IReadOnlyCollection<Guid> matchedIds,
        IReadOnlyList<CampaignRewardTierProposal> tiers)
    {
        var required = new HashSet<Guid>();
        if (basis is null || !CampaignRewardGoodsScope.TryCreate(basis, matchedIds, terms.SellerPartyId, null, out var scope)
            || scope is null || scope.Currency.Code != terms.Document.Currency || scope.Currency.Scale != terms.CurrencyScale)
            return required;
        var tierByBenefit = tiers.ToLookup(t => t.BenefitId);
        var original = terms.Gifts.ToLookup(g => (g.BenefitId, g.GiftItemId, g.TierGiftId));
        foreach (var b in terms.Document.Benefits.Where(Supports))
            if (SelectWanted(b, terms, scope, matchedIds, tierByBenefit[b.BenefitId].ToArray(),
                out var wanted, out _, out _) is null)
                foreach (var w in wanted)
                    foreach (var g in original[(b.BenefitId, w.TierId is null ? (Guid?)w.Row.RowId : null,
                        w.TierId is null ? null : (Guid?)w.Row.RowId)])
                        required.Add(g.CommitmentId);
        return required;
    }


    /// <summary>Full S14 read must retain all potentially reachable tier commitments, not
    /// only tiers reached by the independent S13 calculation. This is owner-read scope,
    /// not an award or a requirement that every optional tier is currently available.</summary>
    public static IReadOnlySet<Guid> RequiredCompositionMandatoryCommitments(CampaignRewardSnapshotTerms terms,
        IReadOnlySet<Guid> independentRequired)
    {
        var required = independentRequired.ToHashSet();
        var tierBenefits = terms.Document.Benefits.Where(b => b.Form == CampaignContractRules.Tiered
            && b.Tiers.Any(t => t.Gifts.Count > 0)).Select(b => b.BenefitId).ToHashSet();
        foreach (var g in terms.Gifts)
            if (tierBenefits.Contains(g.BenefitId) && g.TierGiftId.HasValue)
                required.Add(g.CommitmentId);
        return required;
    }

    // One exact row verifier for all-gifts, reached tiers and customer choice. No I/O.
    private static bool TryVerifyRow(BenefitInput b, CampaignRewardSnapshotTerms terms, Wanted w,
        CampaignRewardCandidateFacts facts,
        ILookup<(Guid, Guid?, Guid?), CampaignRewardGiftCommitment> originals,
        ILookup<(Guid, Guid?, Guid?), CampaignRewardEffectiveGift> bindings,
        ILookup<Guid, CampaignRewardGiftSupply> supplies, FundingPlanInput? plan, IReadOnlySet<Guid> partners,
        bool marketplace, string market, int channel, out Verified? verified, out string reason)
    {
        verified = null;
        reason = "GIFT_COMMITMENT_UNPROVED";
        var key = (b.BenefitId, w.TierId is null ? (Guid?)w.Row.RowId : null, w.TierId is null ? null : (Guid?)w.Row.RowId);
        var o = originals[key].ToArray();
        var binding = bindings[key].ToArray();
        if (o.Length != 1 || binding.Length != 1 || !CampaignRewardGiftEconomics.TryVerify(terms, b, w.Row,
                w.TierId.HasValue, o[0], binding[0], plan, partners, marketplace, market, channel, out var effective))
            return false;
        if (w.CountCap is > 0 && binding[0].AgreementId is not null
            && (binding[0].Original.RowKind != effective!.RowKind
                || effective.RowKind == "offer" && binding[0].Original.ReferenceOfferId != effective.ReferenceOfferId))
        {
            reason = "GIFT_CAP_UNIT_AMBIGUOUS";
            return false;
        }
        var proof = supplies[effective!.CommitmentId].ToArray();
        if (facts.RoundingMode is not { } rounding || proof.Length != 1 || !ValidSupply(effective, proof[0], rounding))
        {
            reason = "GIFT_SUPPLY_FACTS_UNPROVED";
            return false;
        }
        verified = new(w, binding[0], effective, proof[0]);
        return true;
    }

    // Preparation establishes only physical feasibility. Choice previews reuse it without
    // computing awarded monetary cost or funding shares for any unselected alternative.
    private static bool TryPrepareIntent(IReadOnlyList<Verified> verified, long repeats,
        IReadOnlyDictionary<Guid, decimal>? paidDemand, out PreparedIntent? intent, out string problem)
    {
        intent = null;
        problem = "GIFT_OWNER_FACTS_UNPROVED";
        if (paidDemand is null || repeats <= 0
            || verified.Select(v => v.Effective.CommitmentId).Distinct().Count() != verified.Count) return false;
        var allDemand = new Dictionary<Guid, Demand>();
        var prepared = new List<PreparedGift>();
        try
        {
            foreach (var v in verified)
            {
                var e = v.Effective;
                decimal qty = checked(e.Quantity * repeats);
                if (!CampaignQuantity.IsExactAtAnyScale(qty, e.RowKind == "bundle" ? 0 : 6))
                { problem = "GIFT_ARITHMETIC_INVALID"; return false; }
                var components = new List<CampaignRewardGiftAwardComponent>();
                foreach (var c in v.Supply.Components.OrderBy(c => c.Offer.OfferId))
                {
                    var needed = checked(qty * c.UnitsPerGift);
                    if (!CampaignRewardMath.TryQuantity(needed, c.Quantity.DecimalPlaces, c.Quantity.Step, false, false, out _))
                    { problem = "GIFT_QUANTITY_UNPROVED"; return false; }
                    var sum = needed;
                    if (allDemand.TryGetValue(c.Offer.OfferId, out var old))
                    {
                        // Same owner/stock/UOM context; coefficients can differ among gift rows.
                        if (old.Source.Offer != c.Offer || old.Source.Quantity != c.Quantity
                            || old.Source.FulfillmentResponsibility != c.FulfillmentResponsibility
                            || old.Source.FulfillmentShippingTypeId != c.FulfillmentShippingTypeId
                            || old.Source.PhysicalWeightGrams != c.PhysicalWeightGrams)
                        { problem = "GIFT_SUPPLY_FACTS_UNPROVED"; return false; }
                        sum = checked(old.Quantity + needed);
                    }
                    if (!CampaignRewardMath.TryQuantity(sum, c.Quantity.DecimalPlaces, c.Quantity.Step, false, false, out _))
                    { problem = "GIFT_QUANTITY_UNPROVED"; return false; }
                    allDemand[c.Offer.OfferId] = new(c, sum);
                    components.Add(new(c.Offer.OfferId, c.Offer.VariantId, c.Offer.SellerId, c.UnitsPerGift, needed, c.Quantity));
                }
                prepared.Add(new(v, qty, components.AsReadOnly()));
            }
            var demand = new List<CampaignRewardGiftDemand>(allDemand.Count);
            foreach (var (offerId, d) in allDemand.OrderBy(p => p.Key))
            {
                var c = d.Source;
                var paid = paidDemand.GetValueOrDefault(offerId);
                if (!CampaignRewardMath.TryQuantity(paid, c.Quantity.DecimalPlaces, c.Quantity.Step, false, true, out _)
                    || c.Offer.AvailableQuantity is not decimal available || available < 0)
                { problem = "GIFT_SUPPLY_FACTS_UNPROVED"; return false; }
                if (checked(paid + d.Quantity) > available)
                { problem = "GIFT_UNAVAILABLE"; return false; }
                demand.Add(new(offerId, c.Offer.VariantId, c.Offer.SellerId, paid, d.Quantity, available));
            }
            intent = new(prepared.AsReadOnly(), demand.AsReadOnly());
            problem = "";
            return true;
        }
        catch (OverflowException) { problem = "GIFT_ARITHMETIC_INVALID"; return false; }
    }

    private static bool TryValueIntent(PreparedIntent prepared, out long totalCost,
        out IReadOnlyList<CampaignRewardGiftAwardRow> award)
    {
        totalCost = 0;
        award = [];
        var rows = new List<CampaignRewardGiftAwardRow>();
        foreach (var row in prepared.Rows)
        {
            var v = row.Verified;
            var e = v.Effective;
            if (!CampaignRewardGiftEconomics.TryValue(e, row.Quantity, out var cost, out var shares)
                || !CampaignRewardMath.TryAddMinor(totalCost, cost, out var nextCost)) return false;
            totalCost = nextCost;
            rows.Add(new(v.Wanted.Row.RowId, v.Wanted.TierId, v.Binding.Original.CommitmentId, e.CommitmentId,
                v.Binding.SupplierRequestId, v.Binding.AgreementId, v.Binding.AgreementFingerprint, v.Binding.ProposalVersion,
                e.SupplierPartyId, e.PlanId, e.Authority, e.RowKind, e.ReferenceOfferId, e.BundleId, e.BundleRevision,
                v.Supply.CompositionFingerprint, e.PriceId, e.Quantity, row.Quantity, e.UnitPriceMinor, e.TotalMinor, cost,
                shares, row.Components));
        }
        award = rows.AsReadOnly();
        return true;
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
