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
}
