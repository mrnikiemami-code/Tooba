using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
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
}
