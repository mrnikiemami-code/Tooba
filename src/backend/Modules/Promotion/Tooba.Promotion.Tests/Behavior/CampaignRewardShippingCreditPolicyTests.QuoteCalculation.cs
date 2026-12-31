using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    // Test fixture material only; production obtains the same shape from a
    // separately signed quote-facts projection and real primary owner reads.
    private static (CampaignCompositionCandidateSet Set, CampaignSelectedCompositionEvidence Evidence,
        CampaignQuoteOwnerEvidence Owner) QuoteAcceptance(SearchFixture f, int channel)
    {
        var (set, evidence, accepted) = Acceptance(f);
        var h = accepted.Header;
        var customer = Id(21010);
        var partition = new string('a', 64);
        var proofs = accepted.Proofs.Where(p => p.Kind != CampaignAcceptedProofKind.Checkout)
            .Select(p => p.Kind switch
            {
                CampaignAcceptedProofKind.Partition => p with { Version = partition },
                CampaignAcceptedProofKind.Payment => p with { Key = h.CartId.ToString("N") },
                _ => p
            }).Append(new(CampaignAcceptedProofKind.Customer, customer.ToString("N"),
                "TEST-ONLY-CUSTOMER", "1", At, At.AddHours(1))).ToArray();
        var owner = new CampaignQuoteOwnerEvidence(true, CampaignEconomicReadWindow.FromAccepted(h),
            h.Subject with { CustomerId = customer }, new string('b', 64), "TEST-ONLY-QUOTE",
            partition, accepted.InvocationBaselineFingerprint, accepted.Ttl, accepted.Payment, null,
            accepted.Publications, accepted.Consents, proofs, accepted.Reversals);
        return (set, evidence with
        {
            Shipping = evidence.Shipping with { SalesChannel = channel },
            Funding = evidence.Funding.Select(x => x with { SalesChannel = channel }).ToArray(),
            CapacityOwner = evidence.CapacityOwner with { SalesChannel = channel, CustomerId = customer,
                CustomerProofReference = "TEST-ONLY-CUSTOMER" }
        }, owner);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void S15_proposal_runs_actual_evaluator_for_direct_and_marketplace_channel(int channel)
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, evidence, owner) = QuoteAcceptance(f, channel);
        var a = f.First.Authority with { SalesChannel = channel };
        CampaignQuoteCalculation Run(CampaignQuoteOwnerEvidence o) =>
            CampaignAcceptedPlanPolicy.EvaluateProposal(set, a, f.Capacity, f.First.Policy, evidence, o, StageBudget(), default);
        var result = Run(owner);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        Assert.NotNull(result.Selection?.WinnerReceipt);
        Assert.NotNull(result.ProposalId);
        Assert.NotNull(result.MaterialFingerprint);
        Assert.Equal(result.MaterialFingerprint, Run(owner).MaterialFingerprint);
        Assert.Equal(result.MaterialFingerprint, Run(owner with { Proofs = owner.Proofs.Reverse().ToArray() }).MaterialFingerprint);
        var changed = Run(owner with { Proofs = owner.Proofs.Select(p =>
            p.Kind == CampaignAcceptedProofKind.CandidateSources && p.Key == f.Second.Source.Candidate.Id.RevisionId.ToString("N")
                ? p with { Version = "2" } : p).ToArray() });
        Assert.Equal(CampaignCompositionStatus.Evaluated, changed.Status);
        Assert.Equal(result.ProposalId, changed.ProposalId);
        Assert.NotEqual(result.MaterialFingerprint, changed.MaterialFingerprint);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, Run(owner with { Proofs = owner.Proofs
            .Where(p => p.Kind != CampaignAcceptedProofKind.Payment).ToArray() }).Status);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, Run(owner with { Window = owner.Window with { ValidUntil = At } }).Status);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, Run(owner with { Proofs = owner.Proofs
            .Append(new(CampaignAcceptedProofKind.Checkout, Id(21001).ToString("N"), "TEST-ONLY", "1", At, At.AddHours(1)))
            .ToArray() }).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(6)]
    public void S15_unknown_economic_channel_is_not_direct(int? channel) =>
        Assert.False(CampaignEconomicSalesChannel.IsKnown(channel));

    [Fact]
    public void S15_shadow_requires_identical_quote_subject_window_and_material_and_never_certifies_funding()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, evidence, owner) = QuoteAcceptance(f, 1);
        var result = CampaignAcceptedPlanPolicy.EvaluateProposal(set, f.First.Authority, f.Capacity, f.First.Policy,
            evidence, owner, StageBudget(), default);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        var shipping = result.Selection!.WinnerReceipt!.Calculation.Calculation.Calculation.ShippingPhase;
        var lines = evidence.Basis.Money.Groups.SelectMany(g => g.Lines.Select(l =>
            new CampaignLegacyShadowLine(l.LineId, g.Key.SellerId, g.Key.Price.PriceId, l.ScaledQuantity,
                l.BaseMinor, 0, l.BaseMinor, [], false))).ToArray();
        var capture = new CampaignLegacyQuoteShadowCapture(owner.Window, owner.Subject, owner.RequestFingerprint,
            evidence.Basis.EvaluatedAt, owner.InvocationBaselineFingerprint, evidence.Basis.StableMaterialFingerprint,
            shipping.OriginalShippingMinor, lines);
        PromotionShadowAssessment Compare(CampaignLegacyQuoteShadowCapture? old) =>
            CampaignPromotionShadowPolicy.CompareProposal(old, result, evidence, owner, StageBudget(), default);
        var compared = Compare(capture);
        Assert.Equal(PromotionShadowStatus.Compared, compared.Status);
        Assert.True(compared.Differences.HasFlag(PromotionShadowDifferences.AdditionalRewardDimension));
        Assert.False(compared.FundingParityProved);
        Assert.Equal(PromotionShadowReason.MissingVerifiedFacts, Compare(null).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { RequestFingerprint = new string('f', 64) }).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { EvaluatedAt = At.AddSeconds(1) }).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { Subject = owner.Subject with { CustomerId = Id(99999) } }).Reason);
    }

    [Fact]
    public void S15_scenario_economics_reuses_quote_receipt_without_quote_identity()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, evidence, owner) = QuoteAcceptance(f, 1);
        var result = CampaignAcceptedPlanPolicy.EvaluateProposal(set, f.First.Authority,
            f.Capacity, f.First.Policy, evidence, owner, StageBudget(), default);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Status);
        var receipt = result.Selection!.WinnerReceipt!;
        var economics = CampaignQuoteProjection.ProjectEconomics(result.Selection, evidence, StageBudget(), default);
        Assert.NotNull(economics);
        Assert.Equal(receipt.RemainingDirectPayableMinor, economics.MerchandiseNetMinor + economics.ShippingNetMinor);
        var h = owner.Window;
        var identity = new PromotionQuoteIdentity(h.CartId, h.CartVersion, economics.Currency.Code, economics.Currency.Scale,
            h.Policy.Version, h.Policy.Fingerprint, h.Generation, result.ProposalId!, result.MaterialFingerprint!,
            h.ValidFrom, h.ValidUntil, evidence.Shipping.Selection.SelectionRevision, owner.Payment.MethodId);
        var quote = CampaignQuoteProjection.Project(identity, result.Selection, evidence, StageBudget(), default);
        Assert.NotNull(quote);
        Assert.Equal(economics.CampaignId, quote.CampaignId);
        Assert.Equal(economics.MerchandiseNetMinor, quote.MerchandiseNetMinor);
        Assert.Equal(economics.ShippingNetMinor, quote.ShippingNetMinor);
        // The scenario projection needs no proposal key; a malformed checkout
        // identity must still remain unusable in the actual quote path.
        Assert.Null(CampaignQuoteProjection.Project(identity with { ProposalId = "scenario" },
            result.Selection, evidence, StageBudget(), default));
    }

}
