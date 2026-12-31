using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void V06_exact_aggregate_cap_60_20_30_reprices_credit_and_conserves_actual_funding_and_capacity()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var giftlessCredit = Credit() with { BenefitId = Id(802), CreditPercentageBps = 556 };
        var selection = Selection(Group(10, 40, Seller, "post", 1), Group(11, 0, OtherSeller, "express", 2))
            with { NonShippablePaidLineIds = [] };
        var (stage, deferred) = Deferred(Stage([cash, Shipping("percentage"), giftlessCredit],
            selection, orderCap: 100, creditCapApproved: true, purchaseMinor: 600));
        var (seed, funding) = Fund(stage, budgetCap: 100);
        var terms = seed.Source.Terms;
        var plan = Assert.Single(terms.Document.FundingPlans);
        var shared = plan with { Mode = "shared", Allocations =
            [new(Id(18002), "platform", null, 3333), new(Id(18004), "seller", null, 6667)] };
        var f = seed with { Source = seed.Source with { Terms = terms with
            { Document = terms.Document with { FundingPlans = [shared] } } } };
        var campaign = f.Source.Candidate.Id.CampaignId;
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, campaign, "IRR"), "budget", 100);
        var orders = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, campaign), "orders", null);
        var platform = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, campaign, "IRR", "platform"), "platform", null);
        var seller = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, campaign, "IRR", "seller", Seller), "seller", null);
        var owner = CapacityOwner(f, [budget, orders, platform, seller]);
        var snapshot = CapacitySnapshot(f, CapacityEntry(budget, 100));
        CampaignSelectedPlanFenceResult Run(CampaignCompositionCapacitySnapshot cap) =>
            CampaignSelectedPlanFence.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
                [deferred], [funding], cap, owner, StageBudget(), default);
        var result = Run(snapshot);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, result.Status);
        var receipt = result.Receipt!;
        Assert.Equal(1160L, receipt.RemainingDirectPayableMinor); // 1200 paid + 40 shipping - 60 - 20; credit not payable
        var actual = receipt.Calculation.Calculation;
        var cap = Assert.Single(actual.Calculation.OrderCaps);
        Assert.Equal(110L, cap.RequestedMinor);
        Assert.Equal(100L, cap.AwardedMinor);
        Assert.True(cap.CreditRecalculated);
        Assert.False(cap.DirectRecalculated);
        Assert.Equal(30L, Assert.Single(actual.Calculation.Deferred).Credit!.Demand.RequestedMinor);
        Assert.Equal(20L, actual.Calculation.Deferred[0].Credit!.AwardMinor);
        var money = Assert.Single(actual.Calculation.ShippingPhase.GiftPhase.Merchandise.Steps);
        Assert.Equal(60L, money.DiscountMinor);
        Assert.Equal(1L, Assert.Single(money.QuantitySlices).QuantityScaled);
        Assert.Equal(540L, actual.Calculation.ShippingPhase.GiftPhase.Merchandise.RemainingByLine[Id(1)]);
        Assert.Equal(600L, actual.Calculation.ShippingPhase.GiftPhase.Merchandise.RemainingByLine[Id(2)]);
        Assert.Equal(20L, Assert.Single(actual.Calculation.ShippingPhase.Shipping).Proposal.Calculation!.DiscountMinor);
        var costs = Assert.Single(actual.Campaigns);
        Assert.Equal(100L, costs.TotalCostMinor);
        foreach (var benefit in costs.Benefits)
        {
            var amount = benefit.Cost.Portions.Sum(p => p.Minor);
            Assert.Equal(amount, benefit.Funding.Shares.Sum(p => p.Minor));
            Assert.Equal(10000, benefit.AuthoredPlan.Allocations.Sum(a => a.ShareBps!.Value));
            Assert.Equal(amount == 60 ? 20L : 7L, benefit.Funding.Shares.Single(p => p.PartyType == "platform").Minor);
            Assert.All(benefit.Funding.Shares, p => Assert.Equal(Seller, p.AttributedSellerPartyId));
        }
        Assert.Equal(34L, costs.Funders.Single(p => p.PartyType == "platform").Minor);
        Assert.Equal(66L, costs.Funders.Single(p => p.PartyType == "seller").Minor);
        Assert.Equal(100L, receipt.Calculation.Movements.Single(m => m.Binding.Identity.Kind == CampaignSelectedMovementKind.LifetimeBudget).Units);
        Assert.Equal(1L, receipt.Calculation.Movements.Single(m => m.Binding.Identity.Kind == CampaignSelectedMovementKind.OrderCount).Units);
        Assert.Equal(100L, Assert.Single(receipt.Calculation.AdditionalDemands).Units);
        Assert.True(CampaignCanonicalWriter.IsFingerprint(receipt.CommitmentFingerprint));
        Assert.Null(Run(CapacitySnapshot(f, CapacityEntry(budget, 99))).Receipt);

        // Protected fixed deferred award cannot be divided simply to hit the cap.
        var (fixedFixture, fixedProof) = Deferred(Stage([cash, Shipping("percentage"),
            Credit("fixed") with { BenefitId = Id(802), CreditAmountMinor = 30 }], selection,
            orderCap: 100, creditCapApproved: true, directCapApproved: true, purchaseMinor: 600));
        Assert.Null(RunDeferred(fixedFixture, fixedProof).Preview);
    }

    [Fact]
    public void V06_extra_unmatched_paid_lines_and_shipping_groups_charge_only_partition_preparation_not_each_alternative()
    {
        var f = SearchStage();
        var extra = Enumerable.Range(100, 100).Select(i => StagePurchase(i, OtherSeller, 1)).ToArray();
        var basis = CampaignSelectedMerchandiseBasisCompiler.Prepare(f.First.Basis.Scope, f.First.Basis.CartId,
            f.First.Basis.CartVersion, At, "IRR", 0, Tooba.BuildingBlocks.QuantityRoundingMode.Nearest,
            new[] { StagePurchase(1, Seller), StagePurchase(2, OtherSeller) }.Concat(extra).ToArray(), StageBudget(), default).Basis!;
        var addedGroups = Enumerable.Range(100, 100).Select(i => Group(1000 + i, 50, OtherSeller, "post", i)).ToArray();
        var addedRefs = addedGroups.ToDictionary(g => g.GroupId, g => "TEST-ONLY-GROUP-" + g.GroupId.ToString("N"));
        var resources = f.First.Authority.Resources.Concat(extra.Select(p => new CampaignCompositionResourceAuthority(
            new(CampaignCompositionResourceKind.PaidLine, OtherSeller, p.LineId), 0, 1, "TEST-ONLY-LINE", [])))
            .Concat(addedGroups.Select(g => new CampaignCompositionResourceAuthority(
                new(CampaignCompositionResourceKind.ShipmentGroup, g.SellerId, g.GroupId), 0, 1,
                addedRefs[g.GroupId], g.PaidLineIds))).ToArray();
        var authority = f.First.Authority with { Resources = resources,
            OriginalDirectPayableMinor = basis.Money.TotalMinor + 800000 + addedGroups.Sum(g => g.Charge!.ChargeMinor) };
        var shipping = f.First.Evidence with
        {
            Selection = f.First.Evidence.Selection with { Groups = f.First.Evidence.Selection.Groups.Concat(addedGroups).ToArray() },
            GroupProofReferences = f.First.Evidence.GroupProofReferences.Concat(addedRefs).ToDictionary(x => x.Key, x => x.Value)
        };
        var large = f with { First = f.First with { Basis = basis, Authority = authority, Evidence = shipping } };

        (long Work, long Bytes) Measure(SearchFixture fixture, bool second)
        {
            var work = StageBudget(); var before = work.RemainingWork; var bytes = work.RemainingSnapshotBytes;
            var result = SearchRun(fixture, second: second, budget: work);
            Assert.Equal(CampaignCompositionStatus.Evaluated, result.Result.Status);
            Assert.Equal(second ? 400000L : 150000L, result.Result.Winner!.DirectReductionMinor);
            var used = (before - work.RemainingWork, bytes - work.RemainingSnapshotBytes);
            var receipt = result.WinnerReceipt!;
            // Full diagnostics are preserved by the sparse views, including unmatched groups and lines.
            Assert.Equal(fixture.First.Basis.Money.TotalMinor, receipt.Calculation.Calculation.Calculation.ShippingPhase.GiftPhase.Merchandise.RemainingByLine.Values.Sum());
            Assert.Equal(fixture.First.Evidence.Selection.Groups.Count, receipt.Calculation.Calculation.Calculation.ShippingPhase.Groups.Count);
            Assert.Equal(fixture.First.Authority.OriginalDirectPayableMinor - (second ? 400000L : 150000L), receipt.RemainingDirectPayableMinor);
            return used;
        }
        var one = Measure(f, false); var largeOne = Measure(large, false);
        var two = Measure(f, true); var largeTwo = Measure(large, true);
        Assert.Equal(largeOne.Work - one.Work, largeTwo.Work - two.Work);
        Assert.Equal(largeOne.Bytes - one.Bytes, largeTwo.Bytes - two.Bytes);
    }
}
