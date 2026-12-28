using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCompositionInputReaderTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch.AddDays(10);
    private static readonly Guid Cart = Id(100);
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static string Fingerprint => new('a', 64);
    private static CampaignRewardWorkBudget Budget(long work = 1000) => new(new(work, 4096));

    private static CampaignCompositionRevisionHeader Header(int n = 1, string currency = "IRR") =>
        new(Id(n), Id(20 + n), 1, Fingerprint, currency, null, "IR", true, false,
            At.AddDays(-1), At.AddDays(1), At.AddDays(-4), At.AddDays(-3), At.AddDays(-2), At.AddDays(-2));

    private static CampaignCartEligibilityDecision Decision(CampaignCompositionRevisionHeader h, bool? eligible = false) =>
        new(h.Currency, h.CampaignId, h.RevisionId, h.RevisionNumber, Id(40), Id(41), 1, h.TermsFingerprint,
            eligible, "TEST", [], [], [], []);

    private static CampaignCartEligibilityPreview Preview(params CampaignCartEligibilityDecision[] decisions) =>
        new(Cart, 7, At, "IR", "Marketplace", decisions);

    private static CampaignRewardCandidatePreparation Negative(CampaignCartEligibilityDecision d) =>
        new(d, "NOT_ELIGIBLE", null, null);

    [Fact]
    public void Final_fence_requires_exact_frozen_flag_window_and_consent_letter()
    {
        var h = Header();
        var c = new CampaignCompositionSellingConsent(h.RevisionId, Id(70), Id(71), "selling",
            At.AddDays(-3), h.ParticipationDeadline!.Value);
        var proof = new CampaignCompositionEvidence(true, true, ["IRR"], [h], [c]);
        Assert.True(CampaignCompositionInputReader.MatchesFence(proof, [h], [c]));
        Assert.False(CampaignCompositionInputReader.MatchesFence(proof, [h with { CombinableWithCampaigns = false }], [c]));
        Assert.False(CampaignCompositionInputReader.MatchesFence(proof, [h with { PublishedAt = At }], [c]));
        Assert.False(CampaignCompositionInputReader.MatchesFence(proof, [h], [c with { RequestId = Id(72) }]));
        Assert.False(CampaignCompositionInputReader.MatchesFence(proof, [h], []));
        Assert.False(CampaignCompositionInputReader.MatchesFence(proof with { Complete = false }, [h], [c]));
    }

    [Fact]
    public void Only_complete_negative_batches_prove_no_match_and_currency_partitions_do_not_duplicate_campaigns()
    {
        var first = Header();
        var second = Header(2, "USD");
        var a = Decision(first);
        var b = Decision(second);
        var p = new CampaignCompositionEvidence(true, true, ["IRR", "USD"], [first, second], []);
        bool Check(CampaignCartEligibilityPreview preview, CampaignRewardCandidatePreparation[] candidates,
            CampaignCompositionEvidence? evidence) => CampaignCompositionInputReader.IsComplete(preview, candidates, evidence, Budget(), default);
        Assert.True(Check(Preview(a, b), [Negative(a), Negative(b)], p));
        Assert.False(Check(Preview(a), [Negative(a)], p)); // lost decision
        Assert.False(Check(Preview(a, b), [Negative(a), Negative(b)], p with { Currencies = ["IRR"] }));
        Assert.False(Check(Preview(a, b), [Negative(a), Negative(b)], p with { Revisions = [first] }));
        Assert.False(Check(Preview(a, b), [Negative(a), Negative(b)], p with { Revisions = [first, second with { CampaignId = first.CampaignId }] }));
        Assert.False(Check(Preview(a, b), [Negative(a), Negative(b)], p with { Complete = false }));
        Assert.False(Check(Preview(), [], null));
        Assert.True(Check(Preview(), [], new(true, true, ["IRR"], [], [])));
        var unknown = a with { Eligible = null };
        Assert.False(Check(Preview(unknown, b), [Negative(unknown), Negative(b)], p));
        Assert.Throws<CampaignRewardResourceLimitException>(() =>
            CampaignCompositionInputReader.IsComplete(Preview(a, b), [Negative(a), Negative(b)], p, Budget(1), default));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            CampaignCompositionInputReader.IsComplete(Preview(a), [Negative(a)], p, Budget(), new CancellationToken(true)));
    }

    private static BenefitInput TierWithGift() =>
        new(BenefitId: Id(9), Form: "tiered", Family: null, TierBasis: "quantity", TierMode: "highest",
            QuantityPrecision: 0, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: [], CombinationItems: [],
            ShippingMethods: [], Tiers: [new(Id(10), "quantity", 1, null, null, null, [],
                [new(Id(11), "offer", Id(12), null, null, 1)], [])], Caps: []);

    [Fact]
    public void Tier_with_gift_requires_both_proposals_and_exactly_one_cost_vector()
    {
        var b = TierWithGift();
        var d = Decision(Header(), true);
        var stamp = new CampaignRewardScopeStamp(Cart, 7, d.CampaignId, d.RevisionId, Fingerprint, "IRR", 0, []);
        var cost = new CampaignRewardCostProposal(stamp, b.BenefitId, CampaignRewardDeferredStatus.Blocked,
            "TEST", new(null, 0, null, 0, 0), [], new(CampaignRewardFundingStatus.Blocked, "TEST", null, true, [], []));
        var tier = new CampaignRewardTierProposal(b.BenefitId, CampaignRewardGoodsStatus.Blocked, "TEST", null, []);
        var gift = new CampaignRewardGiftProposal(b.BenefitId, CampaignRewardGoodsStatus.Blocked, "TEST", null, []);
        var candidate = new CampaignRewardCandidatePreparation(d, "TEST", null, null, GoodsProposals: [],
            TierProposals: [tier], SetPriceProposals: [], EconomicBundleProposals: [], GiftProposals: [gift],
            GiftChoiceProposals: [], ShippingProposals: [], CreditProposals: [], LoyaltyProposals: [],
            LimitProposal: new(stamp, CampaignRewardDeferredStatus.Blocked, "TEST", null, []), CostProposals: [cost]);
        bool Check(CampaignRewardCandidatePreparation value) => CampaignCompositionInputReader.HasBenefitCoverage(value, [b]);
        Assert.True(Check(candidate)); // independent proposal coverage, NOT an award
        Assert.False(Check(candidate with { GiftProposals = [] }));
        Assert.False(Check(candidate with { TierProposals = [] }));
        Assert.False(Check(candidate with { GiftProposals = [gift, gift] }));
        Assert.False(Check(candidate with { GiftProposals = [gift with { BenefitId = Id(99) }] }));
        Assert.False(Check(candidate with { CostProposals = [] }));
        Assert.False(Check(candidate with { CostProposals = [cost, cost] }));
        Assert.False(Check(candidate with { CreditProposals = null }));
    }

    private static CampaignCompositionPaidInput Paid(int n, Guid seller, decimal quantity = 1.25m)
    {
        var offer = Id(1000 + n);
        var variant = Id(2000 + n);
        var purchase = new CampaignEligiblePurchase(Id(n), seller, offer, variant, Id(3000 + n),
            null, null, quantity, 4m, 4m * quantity, Id(4000 + n), null, null);
        return new(purchase, new(purchase.LineId, new(Id(6000), 2, 0.01m, default),
            new(offer, variant, seller, true, false, null), null));
    }

    [Fact]
    public void Partition_preserves_unmatched_paid_lines_and_absent_negative_only_scale()
    {
        var seller = Id(70);
        var one = Paid(80, seller);
        var unrelated = Paid(81, seller);
        var usd = Paid(82, seller);
        var h = Header(2, "USD");
        var d = Decision(h);
        var proof = new CampaignCompositionEvidence(true, true, ["IRR", "USD"], [h], [],
            new(Cart, 7, null, null, []));
        var paid = new Dictionary<string, IReadOnlyList<CampaignCompositionPaidInput>>
            { ["USD"] = [usd], ["IRR"] = [unrelated, one] };
        var projection = CampaignCompositionPartitionProjection.Build(Preview(d), [Negative(d)], proof,
            paid, null, null, new(new(100000, 100000)), default);
        Assert.NotNull(projection);
        Assert.Equal(new[] { "IRR", "USD" }, projection.Partitions.Select(p => p.Currency));
        Assert.Equal(2, projection.Partitions[0].PaidLines.Count);
        Assert.All(projection.Partitions, p => Assert.Null(p.CurrencyScale));
        Assert.Equal(h.RevisionId, Assert.Single(projection.Partitions[1].NegativeRevisionIds));
        Assert.All(projection.Partitions, p => Assert.Empty(p.Candidates));
        Assert.All(projection.Partitions[0].ResourceSeeds!, r =>
        {
            Assert.Equal(CampaignCompositionResourceKind.PaidLine, r.Key.Kind);
            Assert.Equal(2, r.Scale);
            Assert.Equal(125L, r.QuantityScaled);
        });
        Assert.Null(projection.Scope);
        Assert.Null(CampaignCompositionPartitionProjection.Build(Preview(d), [Negative(d)], proof,
            new Dictionary<string, IReadOnlyList<CampaignCompositionPaidInput>> { ["USD"] = [usd] },
            null, null, Budget(), default));
    }

    [Fact]
    public void Positive_seed_binds_all_benefits_paid_match_sellers_and_required_gates_without_inventing_admission()
    {
        var seller = Id(70);
        var line = Paid(81, seller);
        var other = Paid(82, seller);
        var h = Header();
        var d = Decision(h, true) with { LineIds = [line.Purchase.LineId], Purchases = [line.Purchase] };
        var b = TierWithGift();
        var terms = new CampaignRewardSnapshotTerms(1, 1, h.CampaignId, h.RevisionId, h.SellerPartyId,
            Fingerprint, d.PromotionId!.Value, d.VersionId!.Value, 1, 0,
            new("IRR", h.ParticipationDeadline, [b, b with { BenefitId = Id(93) }], [], null), false, []);
        var c = new CampaignRewardCandidatePreparation(d, "TEST", terms, Fingerprint,
            new(0, default, [line.OwnerFacts!], [], ExecutionGates: ["GATE-GIFT-CHOICE-SCOPE"]));
        var consent = new CampaignCompositionSellingConsent(h.RevisionId, Id(71), seller, "selling",
            At.AddDays(-3), h.ParticipationDeadline!.Value);
        var proof = new CampaignCompositionEvidence(true, true, ["IRR"], [h], [consent], new(Cart, 7, null, null, []));
        var paid = new Dictionary<string, IReadOnlyList<CampaignCompositionPaidInput>> { ["IRR"] = [other, line] };
        CampaignCompositionBatchProjection? Project(IReadOnlyDictionary<string, int>? scales) =>
            CampaignCompositionPartitionProjection.Build(Preview(d), [c], proof, paid, scales, null,
                new(new(100000, 100000)), default);
        Assert.Null(Project(null));
        Assert.Null(Project(new Dictionary<string, int> { ["IRR"] = 2 }));
        var projection = Project(new Dictionary<string, int> { ["IRR"] = 0 });
        Assert.NotNull(projection);
        var partition = Assert.Single(projection.Partitions);
        var seed = Assert.Single(partition.Candidates);
        Assert.Equal(new[] { b.BenefitId, Id(93) }, seed.BenefitIds);
        Assert.Equal(line.Purchase.LineId, Assert.Single(seed.MatchedLineIds));
        Assert.Equal(seller, Assert.Single(seed.AuthorizedPaidSellers));
        Assert.Equal(consent, Assert.Single(seed.SellingConsents));
        Assert.Contains("GATE-COMPOSITION-CONFLICT", seed.RequiredGates);
        Assert.Contains("GATE-GIFT-CHOICE-SCOPE", seed.RequiredGates);
        Assert.Equal(2, partition.PaidLines.Count);
        // Change the supposedly same cart line amount/identity after S13 preparation.
        paid["IRR"] = [other, line with { Purchase = line.Purchase with { Quantity = 2 } }];
        Assert.Null(Project(new Dictionary<string, int> { ["IRR"] = 0 }));
    }

    [Fact]
    public void Bundle_component_resources_are_parent_package_ordinals_and_unknown_owner_is_not_zero()
    {
        var seller = Id(70);
        var lineId = Id(81);
        var bundle = Id(90);
        var purchase = new CampaignEligiblePurchase(lineId, seller, null, null, null, bundle, 5,
            2, 10, 20, Id(91), null, null, Fingerprint, 0);
        var offer = new CampaignRewardOfferFact(Id(92), Id(93), seller, true, false, 20);
        var component = new CampaignRewardComponentFact(offer.OfferId, 3, offer);
        var line = new CampaignCompositionPaidInput(purchase, new(lineId, null, null, [component]));
        var group = new CampaignCompositionShippingGroup(Id(95), seller, "IRR", "method", [lineId]);
        var resources = CampaignCompositionResourceProjection.Project([line], [group], Budget(), default);
        Assert.NotNull(resources);
        Assert.Equal(3, resources.Count);
        var resource = Assert.Single(resources.Where(r => r.Key.Kind == CampaignCompositionResourceKind.PaidBundleComponent));
        Assert.Equal(2L, resource.QuantityScaled); // not 6 component stock units
        Assert.Equal(0, resource.Scale);
        Assert.Equal(bundle, resource.Key.BundleId);
        Assert.Equal(5L, resource.Key.BundleRevision);
        Assert.Equal(offer.OfferId, resource.Key.ComponentOfferId);
        Assert.Null(CampaignCompositionResourceProjection.Project([line with { OwnerFacts = null }], [group], Budget(), default));
        Assert.Null(CampaignCompositionResourceProjection.Project(
            [line with { OwnerFacts = line.OwnerFacts! with { Components = [component, component] } }], [], Budget(), default));
        Assert.Throws<CampaignRewardResourceLimitException>(() =>
            CampaignCompositionResourceProjection.Project([line], [group], Budget(1), default));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            CampaignCompositionResourceProjection.Project([line], [group], Budget(), new CancellationToken(true)));
    }
}
