using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardFactRead(IReadOnlyDictionary<Guid, CampaignRewardCandidateFacts> Candidates, RewardGiftRead? GiftRead = null,
    RewardPartnerRead? PartnerRead = null, RewardSupplyRead? Supply = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<CampaignRewardTierProposal>>? Tiers = null,
    IReadOnlyDictionary<string, int>? CurrencyScales = null,
    QuantityRoundingMode? OwnerRoundingMode = null);

// Owner facts are request-local and intentionally not part of the immutable snapshot cache.
internal sealed class CampaignRewardFactsReader(ICurrencyReferenceReader currencies, ICatalogCheckoutLookup catalog,
    CampaignRewardGiftTermsReader giftTerms, CampaignRewardSupplyReader supplyReader,
    CampaignRewardPartnerReader partners)
{
    internal async Task<RewardFactRead> ReadAsync(
        PreparedCartEligibility prepared, IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots,
        CampaignRewardWorkBudget budget, CancellationToken token, Action? verifyScope = null,
        CampaignRewardGiftChoiceRequest? target = null, CampaignFullGiftChoices? fullChoices = null,
        bool prepareEmptyQuoteBasis = false)
    {
        void Check()
        {
            token.ThrowIfCancellationRequested();
            verifyScope?.Invoke();
        }
        Check();
        if (snapshots.Count == 0 && !prepareEmptyQuoteBasis) return new(new Dictionary<Guid, CampaignRewardCandidateFacts>());
        var candidates = prepared.Batches.SelectMany(b => b.Decisions.Where(d => d.Eligible == true
            && snapshots.ContainsKey(d.RevisionId))).ToArray();
        ChargeWorkBudget(candidates, snapshots, budget);

        IReadOnlyList<SystemCurrencyView> current = [];
        QuantityRoundingMode? rounding = null;
        try { current = await currencies.ListActiveAsync(token); }
        catch (ContractOperationException) when (!token.IsCancellationRequested) { current = []; }
        catch (TimeoutException) when (!token.IsCancellationRequested) { current = []; }
        Check();
        try
        {
            var mode = await catalog.GetGlobalRoundingModeAsync(token);
            if (Enum.IsDefined(mode)) rounding = mode;
        }
        catch (ContractOperationException) when (!token.IsCancellationRequested) { rounding = null; }
        catch (TimeoutException) when (!token.IsCancellationRequested) { rounding = null; }
        Check();
        if (fullChoices is not null) budget.ChargeWork(current.Count);
        var scales = current.GroupBy(c => c.Code, StringComparer.Ordinal)
            .Where(g => g.Count() == 1 && g.Single().DecimalPlaces is >= 0 and <= 4)
            .ToDictionary(g => g.Key, g => g.Single().DecimalPlaces, StringComparer.Ordinal);

        Check();
        if (snapshots.Count == 0)
            return new(new Dictionary<Guid, CampaignRewardCandidateFacts>(), CurrencyScales: scales, OwnerRoundingMode: rounding);
        var result = new Dictionary<Guid, CampaignRewardCandidateFacts>(candidates.Length);
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var terms = snapshots[candidate.RevisionId].Terms;
            var gates = new HashSet<string>(StringComparer.Ordinal);
            var executionGates = new HashSet<string>(CampaignRewardExecutionGatePolicy.FromTerms(terms,
                prepared.Context.Edition.Edition == ToobaEdition.Marketplace), StringComparer.Ordinal);
            int? scale = scales.TryGetValue(terms.Document.Currency, out var configured)
                && configured == terms.CurrencyScale ? configured : null;
            if (!scale.HasValue) gates.Add("CURRENCY_SCALE_UNPROVED");
            if (!rounding.HasValue) gates.Add("ROUNDING_POLICY_UNPROVED");
            var lines = new List<CampaignRewardPaidLineFacts>(candidate.Purchases.Count);
            foreach (var line in candidate.Purchases)
            {
                if (line.RewardFacts is not { } facts || facts.LineId != line.LineId)
                {
                    gates.Add("PAID_LINE_OWNER_FACTS_UNPROVED");
                    continue;
                }
                if (line.Bundle is null && (facts.Quantity is not { } quantity
                    || quantity.UnitOfMeasureId == Guid.Empty || quantity.DecimalPlaces is < 0 or > 6
                    || quantity.Step is <= 0 || !Enum.IsDefined(quantity.RoundingMode)
                    || rounding != quantity.RoundingMode || facts.Offer is not { } offer
                    || offer.OfferId != line.OfferId || offer.SellerId != line.SellerId || offer.VariantId != line.VariantId
                    || !offer.SaleCapable))
                    gates.Add("PAID_QUANTITY_OR_IDENTITY_UNPROVED");
                if (line.Bundle is not null && (facts.Components is not { Count: > 0 }
                    || facts.Components.Any(c => c.Offer is null || !c.Offer.SaleCapable
                        || c.Offer.OfferId != c.OfferId || c.Offer.SellerId != line.SellerId || c.UnitsPerBundle <= 0)))
                    gates.Add("BUNDLE_COMPONENT_FACTS_UNPROVED");
                if (line.SalePrice is not decimal unit || unit < 0 || line.MerchandiseAmount is null || line.PriceId is null
                    || line.PriceId == Guid.Empty || !scale.HasValue || decimal.Round(unit, scale.Value) != unit
                    || facts.Price is not { } price || price.PriceId != line.PriceId || price.Currency != terms.Document.Currency
                    || price.ValidFrom > prepared.At || price.ValidTo is { } end && prepared.At >= end
                    || (line.Bundle is not null
                        ? !price.ImmutableAuthoredAmount || price.Authority != "BundleBase"
                            || price.AuthoredScale != scale || line.PriceCurrencyScale != scale
                        : price.ImmutableAuthoredAmount || string.IsNullOrWhiteSpace(price.OwnerVersion)
                            || price.MerchandisingCampaignId != line.MerchandisingCampaignId
                            || price.Authority != (line.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base")))
                    gates.Add("PAID_PRICE_UNPROVED");
                lines.Add(facts);
            }
            CampaignRewardPaidMoneyBasis? paidMoney = null;
            // The existing store GlobalRoundingMode is the approved financial rounding policy.
            // Use it once for the unrounded group basis, with the Pricing registry currency scale.
            // Do not re-round authored unit prices or use a Promotion-specific default.
            if (scale is int currencyScale && rounding is { } quantityMode
                && !gates.Any(g => g.StartsWith("PAID_", StringComparison.Ordinal)
                    || g == "BUNDLE_COMPONENT_FACTS_UNPROVED")
                && CampaignRewardCurrency.TryCreate(terms.Document.Currency, currencyScale, out var currency))
            {
                if (!CampaignRewardPaidBasisCompiler.TryCompile(currency, quantityMode, quantityMode, prepared.At,
                    candidate.Purchases, out paidMoney, out var blocker))
                    gates.Add(blocker ?? "PAID_MONEY_BASIS_UNPROVED");
            }
            else gates.Add("PAID_MONEY_BASIS_UNPROVED");

            if (target is null && terms.Document.Benefits.Any(b => b.Family == "shipping_discount"))
                gates.Add("GATE-SHIPPING-QUOTE-SCOPE");
            result.Add(candidate.RevisionId, new(scale, rounding, lines.AsReadOnly(),
                gates.Order(StringComparer.Ordinal).ToArray(), ExecutionGates: executionGates.Order(StringComparer.Ordinal).ToArray(),
                PaidMoneyBasis: paidMoney));
        }

        // Paid basis and tiers are resolved once, BEFORE requesting live gift owners.
        var tierProposals = new Dictionary<Guid, IReadOnlyList<CampaignRewardTierProposal>>();
        var mandatoryIds = new Dictionary<Guid, IReadOnlySet<Guid>>();
        var requestedIds = new Dictionary<Guid, IReadOnlySet<Guid>>();
        foreach (var candidate in candidates)
        {
            Check();
            var terms = snapshots[candidate.RevisionId].Terms;
            var owner = result[candidate.RevisionId];
            var tiers = target is null ? CampaignRewardTierScopedPolicy.CalculateIndependent(terms.Document.Benefits,
                owner.PaidMoneyBasis, candidate.Lines, terms.SellerPartyId) : Array.Empty<CampaignRewardTierProposal>();
            tierProposals.Add(candidate.RevisionId, tiers);
            var mandatory = target is null ? CampaignRewardGiftPolicy.RequiredMandatoryCommitments(terms, owner.PaidMoneyBasis, candidate.Lines, tiers)
                : new HashSet<Guid>();
            mandatoryIds.Add(candidate.RevisionId, mandatory);
            var choiceIds = fullChoices is null
                ? CampaignRewardGiftPolicy.RequiredChoiceCommitments(terms, target)
                : CampaignRewardGiftPolicy.RequiredFullChoiceCommitments(terms, fullChoices.ForRevision(candidate.RevisionId));
            // A lower tier can become reached when the selected S14 scope is repriced.
            // Read its actual immutable binding/supply now in the same bounded owner pass;
            // keep mandatory gates for the independent diagnostic unchanged.
            if (fullChoices is not null)
            {
                budget.ChargeWork(terms.Gifts.Count);
                var possible = CampaignRewardGiftPolicy.RequiredCompositionMandatoryCommitments(
                    terms, mandatory);
                requestedIds.Add(candidate.RevisionId, possible.Concat(choiceIds).ToHashSet());
            }
            else requestedIds.Add(candidate.RevisionId, mandatory.Concat(choiceIds).ToHashSet());
        }
        var giftRead = await giftTerms.ReadAsync(prepared, snapshots, budget, token, requestedIds);
        Check();
        var requiresPaidDemand = target is not null || snapshots.Values.Any(s => s.Terms.Document.Benefits.Any(
            b => CampaignRewardEconomicBundlePolicy.Supports(b) || CampaignRewardGiftPolicy.SupportsChoice(b)));
        var demandGiftRead = target?.Selections.SingleOrDefault() is { } chosen
            ? giftRead with { Gifts = giftRead.Gifts.ToDictionary(p => p.Key,
                p => (IReadOnlyList<CampaignRewardEffectiveGift>)p.Value.Where(g =>
                    g.Effective.CommitmentId == chosen.EffectiveCommitmentId).ToArray()) } : giftRead;
        if (fullChoices is not null)
            demandGiftRead = giftRead with { Gifts = giftRead.Gifts.ToDictionary(p => p.Key,
                p =>
                {
                    var selections = fullChoices.ForRevision(p.Key);
                    return (IReadOnlyList<CampaignRewardEffectiveGift>)p.Value.Where(g =>
                        !selections.TryGetValue(g.Original.BenefitId, out var selection)
                        || (g.Original.GiftItemId == selection.Selections[0].RowId
                            && g.Effective.CommitmentId == selection.Selections[0].EffectiveCommitmentId)).ToArray();
                }) };
        var supply = await supplyReader.ReadAsync(prepared, demandGiftRead, rounding, budget, token, requiresPaidDemand);
        Check();
        var partnerRead = await partners.ReadAsync(snapshots, budget, token, target?.BenefitId);
        Check();
        foreach (var candidate in candidates)
        {
            var terms = snapshots[candidate.RevisionId].Terms;
            var previous = result[candidate.RevisionId];
            var gates = previous.UnresolvedGates.ToHashSet(StringComparer.Ordinal);
            var executionGates = (previous.ExecutionGates ?? []).ToHashSet(StringComparer.Ordinal);
            var gifts = giftRead.Gifts.GetValueOrDefault(candidate.RevisionId) ?? [];
            var giftSupply = supply.Rows.GetValueOrDefault(candidate.RevisionId) ?? [];
            gates.UnionWith(MandatoryGiftGates(terms, gifts, giftSupply, mandatoryIds[candidate.RevisionId]));
            var requiredPartners = partnerRead.RequiredByRevision[candidate.RevisionId];
            var eligiblePartners = requiredPartners.Where(partnerRead.Eligible.Contains).Order().ToArray();
            if (eligiblePartners.Length != requiredPartners.Count) gates.Add("PARTNER_OWNER_FACTS_UNPROVED");
            if (requiredPartners.Count > 0) executionGates.Add("GATE-PARTNER-MASTER-REGISTRY");
            result[candidate.RevisionId] = previous with {
                UnresolvedGates = gates.Order(StringComparer.Ordinal).ToArray(), Gifts = gifts, GiftSupply = giftSupply,
                PaidOfferDemand = gifts.Count > 0 || terms.Document.Benefits.Any(b => CampaignRewardEconomicBundlePolicy.Supports(b)
                    || CampaignRewardGiftPolicy.SupportsChoice(b)) ? supply.PaidDemand : null,
                ExecutionGates = executionGates.Order(StringComparer.Ordinal).ToArray(), EligiblePartnerIds = eligiblePartners };
        }
        Check();
        return new(result, giftRead, partnerRead, supply, tierProposals,
            fullChoices is not null ? scales : null, fullChoices is not null ? rounding : null);
    }

    // Optional alternatives are independently filtered by the choice policy. Their
    // absence must not block a different verified option or relax mandatory gift gates.
    internal static IReadOnlyList<string> MandatoryGiftGates(CampaignRewardSnapshotTerms terms,
        IReadOnlyList<CampaignRewardEffectiveGift> gifts, IReadOnlyList<CampaignRewardGiftSupply> supplies,
        IReadOnlySet<Guid>? required = null)
    {
        var choiceBenefits = terms.Document.Benefits.Where(CampaignRewardGiftPolicy.SupportsChoice)
            .Select(b => b.BenefitId).ToHashSet();
        var gates = new List<string>();
        if (required is null && choiceBenefits.Count == 0)
        {
            // Preserve existing nonchoice checks.
            if (gifts.Count != terms.Gifts.Count) gates.Add("GIFT_SUPPLIER_OR_AGREEMENT_UNPROVED");
            if (gifts.Count != supplies.Count || supplies.Any(s => s.Blocker is not null))
                gates.Add("GIFT_SUPPLY_FACTS_UNPROVED");
            return gates;
        }
        var mandatoryIds = required ?? terms.Gifts.Where(g => !choiceBenefits.Contains(g.BenefitId))
            .Select(g => g.CommitmentId).ToHashSet();
        var mandatory = gifts.Where(g => mandatoryIds.Contains(g.Original.CommitmentId)).ToArray();
        if (mandatory.Length != mandatoryIds.Count
            || !mandatory.Select(g => g.Original.CommitmentId).ToHashSet().SetEquals(mandatoryIds))
            gates.Add("GIFT_SUPPLIER_OR_AGREEMENT_UNPROVED");
        var supplyById = supplies.ToLookup(s => s.EffectiveCommitmentId);
        if (mandatory.Any(g =>
        {
            var rows = supplyById[g.Effective.CommitmentId].ToArray();
            return rows.Length != 1 || rows[0].Blocker is not null;
        })) gates.Add("GIFT_SUPPLY_FACTS_UNPROVED");
        return gates;
    }

    // Partner registry belongs to another owner; do not hold the Promotion DB
    // read transaction across that call. It remains advisory until owner admission.
    internal async Task<IReadOnlySet<Guid>> VerifyPartnersAsync(RewardFactRead read,
        CancellationToken token, Action? verifyScope = null)
    {
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        var changed = read.PartnerRead is null ? new HashSet<Guid>()
            : (await partners.VerifyAsync(read.PartnerRead, token)).ToHashSet();
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        return changed;
    }

    // Called inside the SAME scoped PromotionDbContext snapshot as the active
    // revision, selling consents and frozen reward identity fence.
    internal async Task<IReadOnlySet<Guid>> VerifyGiftAsync(PreparedCartEligibility prepared, RewardFactRead read,
        CampaignRewardWorkBudget budget, CancellationToken token, Action? verifyScope = null)
    {
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        var changed = read.GiftRead is null ? new HashSet<Guid>()
            : (await giftTerms.VerifyAsync(prepared, read.GiftRead, budget, token)).ToHashSet();
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        return changed;
    }

    internal static void ChargeWorkBudget(IReadOnlyCollection<EligibilityDecision> candidates,
        IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots, CampaignRewardWorkBudget budget)
    {
        foreach (var candidate in candidates)
        {
            var terms = snapshots[candidate.RevisionId].Terms;
            long relations = 0;
            foreach (var benefit in terms.Document.Benefits)
            {
                relations += 1L + benefit.GiftItems.Count + benefit.SetPriceTargets.Count
                    + benefit.CombinationItems.Count + benefit.ShippingMethods.Count + benefit.Caps.Count;
                foreach (var tier in benefit.Tiers)
                    relations += 1L + tier.Components.Count + tier.Gifts.Count + tier.Caps.Count;
            }
            budget.ChargeProduct(relations, Math.Max(1, candidate.Purchases.Count));
            foreach (var plan in terms.Document.FundingPlans) budget.ChargeWork(1L + plan.Allocations.Count);
            foreach (var gift in terms.Gifts) budget.ChargeWork(1L + gift.Shares.Count);
            budget.ChargeWork(terms.Document.Limits?.FunderLimits.Count ?? 0);
        }
    }
}
