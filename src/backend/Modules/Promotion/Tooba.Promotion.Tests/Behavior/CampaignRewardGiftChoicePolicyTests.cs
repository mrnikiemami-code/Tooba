using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardGiftChoicePolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Id(700);
    private static readonly Guid Unit = Id(701);

    private static EligibilityPurchase Purchase(int line, int offer, decimal quantity, decimal price,
        int precision = 0, decimal? step = null, Guid? unit = null, int? priceKey = null)
    {
        var offerId = Id(1000 + offer);
        var variantId = Id(2000 + offer);
        var priceId = Id(3000 + (priceKey ?? offer));
        return new EligibilityPurchase(Id(line), offerId, Seller, variantId, Id(4000 + offer),
            quantity, price, price * quantity, null, PriceId: priceId)
        {
            RewardFacts = new(Id(line), new(unit ?? Unit, precision, step, QuantityRoundingMode.Nearest),
                new(offerId, variantId, Seller, true, false, null), null,
                new(priceId, "Base", "v1", At, null, "IRR", null, null, false))
        };
    }

    private static CampaignRewardPaidMoneyBasis Paid(params EligibilityPurchase[] lines)
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, QuantityRoundingMode.Nearest,
            QuantityRoundingMode.Nearest, At, lines, out var result, out var blocker), blocker);
        return result!;
    }

    private static BenefitInput Matrix(SetPriceTargetInput[] targets, string binding) =>
        new(BenefitId: Id(1), Form: "single", Family: "set_price", TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: "unit",
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: targets, CombinationItems: [],
            ShippingMethods: [], Tiers: [], Caps: [], SetPriceScopeMode: "items", SetPriceScopeBinding: binding);



    private static BenefitInput Choice(params GiftRowInput[] rows) => Matrix([], "") with
    {
        Family = "gift_choice", SetPriceVariant = null, SetPriceScopeMode = null, SetPriceScopeBinding = null,
        GiftItems = rows, ReceiptMode = "once", ChooseCount = 1
    };

    private static GiftRowInput Offer(int row, int offer, decimal qty) => new(Id(row), "offer", Id(1000 + offer), null, null, qty);

    private static CampaignRewardSupplyComponent Component(int offer, decimal units, decimal available,
        int precision = 0, decimal? step = null, Guid? uom = null) =>
        new(new(Id(1000 + offer), Id(2000 + offer), Seller, false, true, available), units,
            new(uom ?? Unit, precision, step, QuantityRoundingMode.Nearest), "Seller", Id(800), 100);

    private static CampaignRewardGiftSupply Supply(CampaignRewardGiftCommitment g, params CampaignRewardSupplyComponent[] components) =>
        new(g.CommitmentId, g.BundleId is null ? null : new string('b', 64), components, null, g.BundleId, g.BundleRevision);

    private static (CampaignRewardSnapshotTerms Terms, CampaignRewardCandidateFacts Facts) Setup(
        BenefitInput b, CampaignRewardPaidMoneyBasis paid, long unitValue = 5)
    {
        var plan = new FundingPlanInput(Id(80), "campaign_default", null, "seller", [new(Id(81), "seller", null, null)]);
        var rows = b.GiftItems.Select(r => (Row: r, Tier: false))
            .Concat(b.Tiers.SelectMany(t => t.Gifts.Select(r => (Row: r, Tier: true)))).ToArray();
        var commitments = rows.Select((r, n) =>
        {
            long frozen = CampaignContractRules.ComputeAuthorizedGiftValueMinor(unitValue, r.Row.Quantity,
                r.Row.RowKind == "bundle" ? "per_package" : "per_unit");
            return new CampaignRewardGiftCommitment(Id(500 + n), b.BenefitId,
                r.Tier ? (Guid?)null : r.Row.RowId, r.Tier ? r.Row.RowId : (Guid?)null, r.Row.RowKind,
                r.Row.OfferId!.Value, r.Row.BundleId, r.Row.BundleRevision, r.Row.Quantity, Seller, "supplier",
                plan.PlanId, "IR", "IRR", 0, 1, Id(600 + n), unitValue, frozen, At,
                [new(Id(900 + n), Id(81), 0, "seller", null, 10000, frozen)]);
        }).ToArray();
        var terms = new CampaignRewardSnapshotTerms(1, 1, Id(30), Id(31), Seller, new string('a', 64),
            Id(32), Id(33), 1, 0, new("IRR", null, [b], [plan], null), false, commitments);
        var facts = new CampaignRewardCandidateFacts(0, QuantityRoundingMode.Nearest, [], [],
            commitments.Select(g => new CampaignRewardEffectiveGift(g, g, null, null, null, null)).ToArray(),
            [], new Dictionary<Guid, decimal>(), PaidMoneyBasis: paid);
        return (terms, facts);
    }


    private static CampaignRewardGiftChoiceProposal Calc(CampaignRewardSnapshotTerms terms, CampaignRewardCandidateFacts f,
        CampaignRewardGiftChoiceRequest? request = null)
    {
        var ids = f.PaidMoneyBasis!.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray();
        return Assert.Single(CampaignRewardGiftPolicy.CalculateChoices(terms, f, ids, true, "IR", 1, request));
    }

    private static CampaignRewardGiftChoiceRequest Select(CampaignRewardSnapshotTerms terms,
        params CampaignRewardGiftChoiceSelection[] rows) =>
        new(terms.CampaignId, terms.RevisionId, terms.TermsFingerprint, terms.Document.Benefits[0].BenefitId, rows);

    private static (CampaignRewardSnapshotTerms Terms, CampaignRewardCandidateFacts Facts) Fixture()
    {
        var b = Choice(Offer(10, 2, 1), new(Id(11), "bundle", Id(1002), Id(5001), 2, 1), Offer(12, 3, 1), Offer(13, 4, 1));
        var (terms, f) = Setup(b, Paid(Purchase(50, 1, 60, 100)));
        f = f with
        {
            GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 6)),
                Supply(terms.Gifts[1], Component(2, 2, 6)),
                Supply(terms.Gifts[2], Component(3, 1, 0))], // last option has no owner proof
            PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = 4 }
        };
        return (terms, f);
    }

    [Fact]
    public void Complete_checkout_projects_only_proved_option_identities_and_never_a_partial_or_coupon_result()
    {
        var (terms, facts) = Fixture();
        var choice = Calc(terms, facts);
        var decision = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.RevisionId, 1,
            terms.PromotionId, terms.PromotionVersionId, terms.RuleVersion, terms.TermsFingerprint, true, "TEST",
            choice.MatchedLineIds, [], [], []);
        var cart = new CampaignCartEligibilityPreview(Id(79), 7, At, "IR", "Marketplace", [decision]);
        var candidate = new CampaignRewardCandidatePreparation(decision, "TEST", terms, new string('a', 64),
            facts, GoodsProposals: [], TierProposals: [], SetPriceProposals: [], EconomicBundleProposals: [],
            GiftProposals: [], GiftChoiceProposals: [choice], ShippingProposals: [], CreditProposals: [], LoyaltyProposals: []);
        IReadOnlyList<CheckoutGiftChoiceRequirement>? Read(params CampaignRewardCandidatePreparation[] candidates) =>
            CampaignCompositionChoiceProjection.Project(cart, candidates, new(new(100, 4096)), default);
        var group = Assert.Single(Read(candidate)!);
        Assert.Equal(cart.CartId, group.CartId);
        Assert.Equal(7, group.CartVersion);
        Assert.Equal(new[] { Id(10), Id(11) }, group.Options.Select(o => o.Selection.RowId));
        Assert.Equal(terms.TermsFingerprint, group.Options[0].Selection.TermsFingerprint);
        Assert.Equal(Id(5001), group.Options[1].BundleId);
        var json = System.Text.Json.JsonSerializer.Serialize(group);
        Assert.DoesNotContain("SupplierPartyId", json);
        Assert.DoesNotContain("CostMinor", json);
        Assert.DoesNotContain("Agreement", json);
        Assert.Null(Read(candidate with { Terms = terms with { HasCoupon = true } }));
        Assert.Null(Read(candidate, candidate with { Eligibility = decision with { Eligible = null } }));
        Assert.Null(Read(candidate with { GiftChoiceProposals = [choice with {
            Status = CampaignRewardGiftChoiceStatus.GiftUnavailable, Options = [] }] }));
        Assert.Null(Read(candidate with { Facts = facts with { UnresolvedGates = ["OWNER_UNPROVED"] } }));
        Assert.Throws<CampaignRewardResourceLimitException>(() =>
            CampaignCompositionChoiceProjection.Project(cart, [candidate], new(new(1, 4096)), default));
    }

    [Fact]
    public void Full_selection_preserves_other_benefits_and_never_substitutes_a_stale_row()
    {
        var (terms, f) = Fixture();
        var original = Calc(terms, f).Options[0].Selection;
        var second = terms.Document.Benefits[0] with { BenefitId = Id(2), GiftItems = [Offer(20, 5, 1)] };
        var (secondTerms, _) = Setup(second, f.PaidMoneyBasis!);
        var secondGift = secondTerms.Gifts[0] with { CommitmentId = Id(780) };
        terms = terms with { Document = terms.Document with { Benefits = [terms.Document.Benefits[0], second] },
            Gifts = [.. terms.Gifts, secondGift] };
        f = f with { Gifts = [.. f.Gifts!, new CampaignRewardEffectiveGift(secondGift, secondGift, null, null, null, null)],
            GiftSupply = [.. f.GiftSupply!, Supply(secondGift, Component(5, 1, 6))] };
        var request = Select(terms, original);
        var map = new Dictionary<Guid, CampaignRewardGiftChoiceRequest> { [request.BenefitId] = request };
        var required = CampaignRewardGiftPolicy.RequiredFullChoiceCommitments(terms, map);
        Assert.True(required.SetEquals(new[] { original.EffectiveCommitmentId, secondGift.CommitmentId }));
        var ids = f.PaidMoneyBasis!.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray();
        IReadOnlyList<CampaignRewardGiftChoiceProposal> Calculate() =>
            CampaignRewardGiftPolicy.CalculateFullChoices(terms, f, ids, true, "IR", 1, map);
        var results = Calculate();
        Assert.Equal(CampaignRewardGiftChoiceStatus.Selected, results[0].Status);
        Assert.Equal(CampaignRewardGiftChoiceStatus.ChoiceRequired, results[1].Status);
        var other = Assert.Single(results[1].Options).Selection;
        map.Add(second.BenefitId, new(terms.CampaignId, terms.RevisionId, terms.TermsFingerprint, second.BenefitId, [other]));
        Assert.All(Calculate(), p => Assert.Equal(CampaignRewardGiftChoiceStatus.Selected, p.Status));
        map[request.BenefitId] = request with { Selections = [original with { EffectiveCommitmentId = Id(999) }] };
        results = Calculate();
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, results[0].Status);
        Assert.Null(results[0].Calculation);
        Assert.Equal(CampaignRewardGiftChoiceStatus.Selected, results[1].Status);
    }

    [Fact]
    public void Full_selection_index_freezes_input_rejects_duplicates_and_requires_every_selection()
    {
        var (terms, f) = Fixture();
        var option = Calc(terms, f).Options[0].Selection;
        var request = Select(terms, option);
        var selection = new CheckoutGiftSelection(request.CampaignId, request.RevisionId, request.TermsFingerprint,
            request.BenefitId, option.RowId, option.EffectiveCommitmentId, option.CompositionFingerprint);
        CheckoutGiftSelection[] inputs = [selection];
        CampaignRewardWorkBudget Budget() => new(new(100, 4096));
        Assert.True(CampaignFullGiftChoices.TryCreate(inputs, Budget(), default, out var index));
        inputs[0] = selection with { RowId = Id(999) };
        Assert.Equal(option, index!.ForRevision(terms.RevisionId)[request.BenefitId].Selections[0]);
        Assert.False(CampaignFullGiftChoices.TryCreate([selection, selection], Budget(), default, out _));
        Assert.False(CampaignFullGiftChoices.TryCreate([selection with { TermsFingerprint = "stale" }], Budget(), default, out _));
        Assert.Throws<CampaignRewardResourceLimitException>(() =>
            CampaignFullGiftChoices.TryCreate([selection], new(new(3, 4096)), default, out _));
        Assert.False(index.MatchesBatch([], default));
        Assert.False(index.MatchesCandidate(terms.RevisionId, [Calc(terms, f)]));
        Assert.True(index.MatchesCandidate(terms.RevisionId, [Calc(terms, f, request)]));
        Assert.False(index.MatchesCandidate(terms.RevisionId, [Calc(terms, f, request), Calc(terms, f, request)]));
        Assert.False(index.MatchesCandidate(Id(999), [Calc(terms, f, request)]));
        var decision = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.RevisionId, 1,
            terms.PromotionId, terms.PromotionVersionId, terms.RuleVersion, terms.TermsFingerprint, true,
            "TEST", [], [], [], []);
        var candidate = new CampaignRewardCandidatePreparation(decision, "TEST", terms, new string('a', 64),
            GiftChoiceProposals: [Calc(terms, f, request)]);
        Assert.True(index.MatchesBatch([candidate], default));
        Assert.False(index.MatchesBatch([candidate, candidate], default));
        Assert.False(index.MatchesBatch([candidate with { Eligibility = decision with { Eligible = false } }], default));
    }

    [Fact]
    public void Choice_required_filters_unavailable_or_unproved_rows_without_aggregating_alternatives()
    {
        var (terms, f) = Fixture();
        var result = Calc(terms, f);
        Assert.Equal(CampaignRewardGiftChoiceStatus.ChoiceRequired, result.Status);
        Assert.Null(result.Calculation);
        Assert.Equal(new[] { Id(10), Id(11) }, result.Options.Select(o => o.Selection.RowId).ToArray());
        Assert.Equal(Id(1002), result.Options[0].OfferId!.Value);
        Assert.Null(result.Options[1].OfferId);
        Assert.Equal(Id(5001), result.Options[1].BundleId!.Value);
        Assert.Equal(2L, result.Options[1].BundleRevision!.Value);
        Assert.Equal(CampaignRewardGiftChoiceStatus.ChoiceRequired, Calc(terms, f, Select(terms)).Status);
        // Two alternatives share capacity 2; total alternative demand 3 is intentionally
        // not tested as one intent. The customer may choose either, never both.
        Assert.Contains("GATE-GIFT-CHOICE-SCOPE", result.ExecutionGates);
    }

    [Fact]
    public void Selection_values_only_the_exact_selected_bundle_and_no_other_option()
    {
        var (terms, f) = Fixture();
        var option = Calc(terms, f).Options[1];
        var result = Calc(terms, f, Select(terms, option.Selection));
        Assert.Equal(CampaignRewardGiftChoiceStatus.Selected, result.Status);
        Assert.Empty(result.Options);
        var calculation = Assert.IsType<CampaignRewardGiftCalculation>(result.Calculation);
        var row = Assert.Single(calculation.Rows);
        Assert.Equal(option.Selection.RowId, row.RowId);
        Assert.Equal(option.Selection.EffectiveCommitmentId, row.EffectiveCommitmentId);
        Assert.Equal(5L, calculation.ProposedCostMinor);
        Assert.Equal(5L, Assert.Single(row.Shares).ProposedMinor);
        Assert.Equal(0L, calculation.CustomerChargeMinor);
        var demand = Assert.Single(calculation.Demand);
        Assert.Equal(4m, demand.PaidQuantity);
        Assert.Equal(2m, demand.GiftQuantity);
        Assert.Equal(6m, demand.AvailableQuantity);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", result.ExecutionGates);
        // Paid stock changed: selected bundle disappears, do not choose the still-available offer.
        var dropped = Calc(terms, f with { PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = 5 } },
            Select(terms, option.Selection));
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, dropped.Status);
        Assert.Empty(dropped.Options);
        Assert.Null(dropped.Calculation);
    }

    [Fact]
    public void Multiple_foreign_stale_or_invalid_choice_never_yields_an_award_or_fallback()
    {
        var (terms, f) = Fixture();
        var choices = Calc(terms, f).Options;
        var selected = Select(terms, choices[0].Selection);
        foreach (var bad in new[]
        {
            Select(terms, choices[0].Selection, choices[1].Selection),
            Select(terms, choices[0].Selection, choices[0].Selection),
            Select(terms, choices[0].Selection with { RowId = Id(999) }),
            selected with { CampaignId = Id(999) },
            selected with { RevisionId = Id(999) },
            selected with { BenefitId = Id(999) },
            selected with { TermsFingerprint = new string('b', 64) }
        })
        {
            var result = Calc(terms, f, bad);
            Assert.Equal(CampaignRewardGiftChoiceStatus.InvalidChoice, result.Status);
            Assert.Empty(result.Options);
            Assert.Null(result.Calculation);
        }
        var stale = Calc(terms, f, Select(terms, choices[0].Selection with { EffectiveCommitmentId = Id(998) }));
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, stale.Status);
        Assert.Null(stale.Calculation);
        var changed = Calc(terms, f, Select(terms, choices[1].Selection with { CompositionFingerprint = new string('c', 64) }));
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, changed.Status);
        Assert.Empty(changed.Options);
        var absent = Calc(terms, f, Select(terms, new CampaignRewardGiftChoiceSelection(Id(13), terms.Gifts[3].CommitmentId)));
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, absent.Status);
    }

    [Fact]
    public void Cap_zero_and_missing_paid_scope_do_not_expose_options_or_value()
    {
        var (terms, f) = Fixture();
        var b = terms.Document.Benefits[0];
        var capped = terms with { Document = terms.Document with { Benefits = [b with { Caps = [new(b.BenefitId, "count", 0)] }] } };
        var result = Calc(capped, f);
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, result.Status);
        Assert.Empty(result.Options);
        Assert.Null(result.Calculation);
        Assert.Equal(CampaignRewardGiftChoiceStatus.Blocked, Calc(terms, f with { PaidOfferDemand = null }).Status);
        var invalid = terms with { Document = terms.Document with { Benefits = [b with { ChooseCount = 2 }] } };
        Assert.Equal(CampaignRewardGiftChoiceStatus.Blocked, Calc(invalid, f).Status);
        // Cap 1 allows one selected row, not a combined cap over unlike alternative units.
        var positive = terms with { Document = terms.Document with { Benefits = [b with { Caps = [new(b.BenefitId, "count", 1)] }] } };
        Assert.Equal(2, Calc(positive, f).Options.Count);
    }

    [Fact]
    public void Effective_replacement_requires_fresh_option_identity()
    {
        var (terms, f) = Setup(Choice(Offer(10, 2, 1)), Paid(Purchase(50, 1, 60, 100)));
        var original = terms.Gifts[0];
        terms = terms with { SellerPartyId = null };
        var admitted = new CampaignRewardEffectiveGift(original, original, Id(7001), null, null, null);
        f = f with { Gifts = [admitted], GiftSupply = [Supply(original, Component(2, 1, 100))] };
        var old = Assert.Single(Calc(terms, f).Options).Selection;
        var replacement = original with { CommitmentId = Id(330), ReferenceOfferId = Id(1003),
            PriceId = Id(331), UnitPriceMinor = 7, TotalMinor = 7,
            Shares = [new(Id(332), Id(81), 0, "seller", null, 10000, 7)] };
        var approval = new CampaignRewardEffectiveGift(original, replacement, Id(7001), replacement.CommitmentId,
            new string('c', 64), 2);
        f = f with { Gifts = [approval], GiftSupply = [Supply(replacement, Component(3, 1, 100))] };
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, Calc(terms, f, Select(terms, old)).Status);
        var fresh = Assert.Single(Calc(terms, f).Options);
        Assert.Equal(replacement.CommitmentId, fresh.Selection.EffectiveCommitmentId);
        Assert.Equal(original.CommitmentId, fresh.OriginalCommitmentId);
        Assert.Equal(7L, Calc(terms, f, Select(terms, fresh.Selection)).Calculation!.ProposedCostMinor);
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable, Calc(terms, f with
            { Gifts = [approval with { SupplierRequestId = null }] }, Select(terms, fresh.Selection)).Status);
    }

    [Fact]
    public void Optional_choice_owner_failures_do_not_relax_mandatory_gift_gate()
    {
        var (terms, f) = Fixture();
        var gifts = f.Gifts!.Take(1).ToArray();
        Assert.Empty(CampaignRewardFactsReader.MandatoryGiftGates(terms, gifts, [f.GiftSupply![0]]));
        var mandatory = Choice(Offer(100, 5, 1)) with { BenefitId = Id(101), Family = "gift_product", ChooseCount = null };
        var original = terms.Gifts[0] with { CommitmentId = Id(102), BenefitId = mandatory.BenefitId,
            GiftItemId = Id(100), ReferenceOfferId = Id(1005) };
        terms = terms with { Gifts = terms.Gifts.Append(original).ToArray(),
            Document = terms.Document with { Benefits = terms.Document.Benefits.Append(mandatory).ToArray() } };
        Assert.Contains("GIFT_SUPPLIER_OR_AGREEMENT_UNPROVED",
            CampaignRewardFactsReader.MandatoryGiftGates(terms, gifts, [f.GiftSupply[0]]));
        var bound = gifts.Append(new CampaignRewardEffectiveGift(original, original, null, null, null, null)).ToArray();
        var stock = Supply(original, Component(5, 1, 100));
        Assert.Empty(CampaignRewardFactsReader.MandatoryGiftGates(terms, bound, [f.GiftSupply[0], stock]));
        Assert.Contains("GIFT_SUPPLY_FACTS_UNPROVED",
            CampaignRewardFactsReader.MandatoryGiftGates(terms, bound, [f.GiftSupply[0], stock with { Blocker = "MISSING" }]));
    }

    [Fact]
    public void Final_fence_binds_options_and_selected_row_and_no_outcome_for_unknown_target()
    {
        var (terms, f) = Fixture();
        var preview = Calc(terms, f);
        var request = Select(terms, preview.Options[1].Selection);
        var selected = Calc(terms, f, request);
        var d = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.PromotionId, 1,
            terms.RevisionId, terms.PromotionVersionId, 1, terms.TermsFingerprint, true, "ELIGIBLE", [Id(50)], [], [], [])
            with { CampaignId = terms.CampaignId, RevisionId = terms.RevisionId, TermsFingerprint = terms.TermsFingerprint };
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(d, 0, [], [], [], [], [], [preview]));
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(d, 0, [], [], [], [], [], [selected]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d with { LineIds = [Id(51)] }, 0, [], [], [], [], [], [preview]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d with { RevisionId = Id(999) }, 0, [], [], [], [], [], [selected]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d with { TermsFingerprint = "stale" }, 0, [], [], [], [], [], [preview]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d with { Currency = "USD" }, 0, [], [], [], [], [], [selected]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d, 2, [], [], [], [], [], [selected]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(d, 0, [], [], [], [], [], [preview with { Calculation = selected.Calculation }]));
        Assert.True(CampaignRewardBatchReader.ChoiceSelectionMatchesRequest([selected], request));
        Assert.False(CampaignRewardBatchReader.ChoiceSelectionMatchesRequest([selected], null));
        Assert.False(CampaignRewardBatchReader.ChoiceSelectionMatchesRequest([selected], Select(terms, preview.Options[0].Selection)));
        var ready = new CampaignRewardCandidatePreparation(d, "GIFT_CHOICE_PROPOSALS_NOT_ADMITTED", terms, "hash",
            GiftChoiceProposals: [selected]);
        Assert.Equal(CampaignRewardGiftChoiceStatus.Selected,
            CampaignRewardBatchReader.ResolveChoiceRequestStatus(request, [ready], false, true)!.Value);
        Assert.Equal(CampaignRewardGiftChoiceStatus.GiftUnavailable,
            CampaignRewardBatchReader.ResolveChoiceRequestStatus(request, [], false, true)!.Value);
        Assert.Equal(CampaignRewardGiftChoiceStatus.InvalidChoice,
            CampaignRewardBatchReader.ResolveChoiceRequestStatus(request, [], false, false)!.Value);
        Assert.Equal(CampaignRewardGiftChoiceStatus.Blocked,
            CampaignRewardBatchReader.ResolveChoiceRequestStatus(request, [], true, true)!.Value);
        Assert.Equal(CampaignRewardGiftChoiceStatus.InvalidChoice,
            CampaignRewardBatchReader.ResolveChoiceRequestStatus(Select(terms, preview.Options[0].Selection, preview.Options[1].Selection),
                [], false, true)!.Value);
    }
}
