using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionQuoteV2ContractTests
{
    private static PromotionQuoteIdentity Identity() => new(Guid.NewGuid(), 7, "IRR", 0, 1,
        new string('a', 64), 1, new string('b', 64), new string('c', 64),
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5), 2, Guid.NewGuid());

    [Fact]
    public void Negative_incomplete_stale_blocked_and_limited_outcomes_do_not_carry_economics()
    {
        var identity = Identity();
        var empty = PromotionQuoteOutcome.NoEligible(identity);
        Assert.Equal(PromotionQuoteStatus.NoEligible, empty.Status);
        Assert.Equal(identity, empty.Identity);
        Assert.Null(empty.Proposal);
        Assert.Null(empty.GiftChoices);

        var cases = new[]
        {
            (PromotionQuoteOutcome.Incomplete(), PromotionQuoteStatus.IncompleteFacts),
            (PromotionQuoteOutcome.Reprice(), PromotionQuoteStatus.RepriceRequired),
            (PromotionQuoteOutcome.Blocked(), PromotionQuoteStatus.PolicyBlocked),
            (PromotionQuoteOutcome.Limited(), PromotionQuoteStatus.ResourceLimit)
        };
        foreach (var (outcome, status) in cases)
        {
            Assert.Equal(status, outcome.Status);
            Assert.Null(outcome.Proposal);
            Assert.Null(outcome.Identity);
            Assert.Null(outcome.GiftChoices);
        }
    }

    [Fact]
    public void Choice_projection_is_frozen_and_cannot_carry_a_price()
    {
        var identity = Identity();
        var selection = new CheckoutGiftSelection(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var options = new List<CheckoutGiftChoiceOption> { new(selection, "offer", Guid.NewGuid(), null, null) };
        var requirements = new List<CheckoutGiftChoiceRequirement>
        {
            new(identity.CartId, identity.CartVersion, identity.Currency, options)
        };
        var outcome = PromotionQuoteOutcome.ChoiceRequired(requirements);
        options.Clear();
        requirements.Clear();
        Assert.Equal(PromotionQuoteStatus.ChoiceRequired, outcome.Status);
        Assert.Equal(selection, Assert.Single(Assert.Single(outcome.GiftChoices!).Options).Selection);
        Assert.Null(outcome.Identity);
        Assert.Null(outcome.Proposal);
        Assert.Throws<ArgumentException>(() => PromotionQuoteOutcome.ChoiceRequired([]));
    }

    [Fact]
    public void Proposal_keeps_direct_gift_and_deferred_awards_separate_from_acceptance()
    {
        var identity = Identity();
        var campaign = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var gift = new PromotionQuoteGift(new(campaign, revision, new string('d', 64), benefit,
            Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(), null, null, 1m, 0);
        var proposal = new PromotionQuoteProposal(identity, campaign, revision, 2, new string('d', 64),
            [new(lineId, seller, Guid.NewGuid(), 2.5m, 1, 100, 90, [new(benefit, 25, 25, 100, 10, 90)])],
            [new(Guid.NewGuid(), seller, 2, [lineId], 20, 15, [new(benefit, 5)])], [],
            [gift], [new(benefit, 7, null), new(Guid.NewGuid(), null, 3)], 100, 90, 20, 15);
        var outcome = PromotionQuoteOutcome.Quoted(proposal);
        Assert.Equal(PromotionQuoteStatus.Quoted, outcome.Status);
        Assert.Same(identity, outcome.Identity);
        Assert.Same(proposal, outcome.Proposal);
        Assert.Equal(0L, gift.CustomerChargeMinor);
        Assert.Equal(90L, proposal.MerchandiseNetMinor);
        Assert.Equal(15L, proposal.ShippingNetMinor);
        Assert.Equal(7L, proposal.DeferredAwards[0].CreditMinor);
        Assert.Equal(3L, proposal.DeferredAwards[1].LoyaltyPoints);
        Assert.Null(outcome.GiftChoices);
        var json = JsonSerializer.Serialize(outcome);
        Assert.DoesNotContain("AcceptedPlanFingerprint", json);
        Assert.DoesNotContain("OrderIntentId", json);
        Assert.DoesNotContain("Funding", json);
        Assert.DoesNotContain("CanAccept", json);
        Assert.DoesNotContain("FinalPayable", json);
    }

    [Fact]
    public void Quote_reuses_identity_only_input_and_does_not_serialize_guest_secret()
    {
        var input = new CheckoutAssessmentRequest(Guid.NewGuid(), 7, "guest-secret",
            new("IRR", Guid.NewGuid()), ProtectedCouponReference: Guid.NewGuid());
        Assert.DoesNotContain("guest-secret", input.ToString());
        Assert.DoesNotContain("guest-secret", JsonSerializer.Serialize(input));
        var method = typeof(IPromotionQuoteV2).GetMethod(nameof(IPromotionQuoteV2.QuoteCartAsync))!;
        Assert.Equal(typeof(CheckoutAssessmentRequest), method.GetParameters()[0].ParameterType);
    }
}
