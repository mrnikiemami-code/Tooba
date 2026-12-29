using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void V09_test_fixture_uses_real_accepted_plan_revalidation_in_both_editions(bool marketplace)
    {
        var edition = marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore;
        var scope = new CampaignPolicyScope("v09-test", edition, marketplace ? null : "v09-tenant", Guid.NewGuid(), "IR");
        var subject = new CampaignPlanSubject(Guid.NewGuid(), Guid.NewGuid(), null);
        var plan = PrepareV09Fence(scope, subject, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, At);
        Assert.Equal(scope, plan.Receipt.Header.Scope);
        Assert.Equal(subject, plan.Receipt.Header.Subject);
        Assert.Single(plan.Receipt.Winner.CandidateIds);
        Assert.Equal(3, plan.Receipt.LocalFence.Buckets.Count);
    }

    // Test-only facts; the real domain evaluator and Revalidate produce the receipt.
    // No fabricated Revalidated flag, production registration or owner approval.
    internal static PromotionReservePreparedPlan PrepareV09Fence(CampaignPolicyScope scope, CampaignPlanSubject subject,
        Guid cartId, Guid checkoutId, Guid orderIntentId, Guid paymentId, long generation, DateTimeOffset at)
    {
        var (f, funding) = Fund(Stage([Shipping("percentage")], maximumStack: 1,
            secondSeller: scope.Edition == ToobaEdition.Marketplace,
            scopeOverride: scope, atOverride: at, cartOverride: cartId));
        var a = f.Authority;
        var s = f.Evidence;
        var c = f.Source.Candidate;
        var t = f.Source.Terms;
        var id = c.Id.CampaignId;
        var bindings = new[]
        {
            Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "v09-budget", null),
            Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "v09-order", null),
            Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "v09-funder", null)
        };
        var header = new CampaignPlanHeader(scope, subject, cartId, a.CartVersion, checkoutId, orderIntentId,
            a.Currency.Code, a.Currency.Scale, f.Policy.Identity, generation, at, at.AddMinutes(5));
        var proofs = new List<CampaignAcceptedProof>();
        void Add(CampaignAcceptedProofKind kind, string key, string reference = "TEST-ONLY-PROOF", string version = "1")
            => proofs.Add(new(kind, key, reference, version, at, at.AddHours(1)));
        Add(CampaignAcceptedProofKind.Checkout, checkoutId.ToString("N"));
        Add(CampaignAcceptedProofKind.Partition, cartId.ToString("N"));
        Add(CampaignAcceptedProofKind.Payment, checkoutId.ToString("N"), "TEST-ONLY-PAYMENT");
        Add(CampaignAcceptedProofKind.Customer, subject.CustomerId!.Value.ToString("N"), "TEST-ONLY-CUSTOMER");
        foreach (var group in f.Basis.Money.Groups)
            Add(CampaignAcceptedProofKind.Price, group.Key.Price.PriceId.ToString("N"), version: group.Key.Price.OwnerVersion!);
        foreach (var reference in a.Resources.Select(r => r.ProofReference).Distinct(StringComparer.Ordinal))
            Add(CampaignAcceptedProofKind.Resource, reference, reference);
        Add(CampaignAcceptedProofKind.ShippingSelection, cartId.ToString("N"), s.SelectionProofReference,
            s.Selection.SelectionRevision.ToString(CultureInfo.InvariantCulture));
        foreach (var group in s.Selection.Groups)
            Add(CampaignAcceptedProofKind.ShippingGroup, group.GroupId.ToString("N"), s.GroupProofReferences[group.GroupId],
                group.Charge!.CaptureRevision.ToString(CultureInfo.InvariantCulture));
        foreach (var b in bindings)
            Add(CampaignAcceptedProofKind.Capacity, "claim:" + b.BucketKey, b.ProofReference, b.OwnerVersion.ToString(CultureInfo.InvariantCulture));
        Add(CampaignAcceptedProofKind.CandidateSources, c.Id.RevisionId.ToString("N"));
        Add(CampaignAcceptedProofKind.FundingSources, c.Id.RevisionId.ToString("N"), funding.FundingProofReference);
        var publication = new CampaignAcceptedPublication(new(id, c.Id.RevisionId, c.CommercialRevision,
            t.PromotionId, t.PromotionVersionId, t.RuleVersion, c.TermsFingerprint, f.Source.PayloadHash!,
            c.SellerPartyId, 1, 1, false), true, true, "TEST-ONLY-PUBLICATION", at, at.AddHours(1), []);
        var fp = Assert.Single(t.Document.FundingPlans);
        var allocation = Assert.Single(fp.Allocations);
        var reversal = new CampaignAcceptedReversal(c.Id.RevisionId, fp.PlanId, allocation.AllocationId,
            CampaignRewardCostDimension.Shipping, "seller", Seller, Seller, "TEST-ONLY-REVERSAL", "1", at, at.AddHours(1));
        var evidence = new CampaignSelectedCompositionEvidence(f.Basis, [f.Source], [], s, [], [funding],
            CapacityOwner(f, bindings, subject.CustomerId));
        var owner = new CampaignAcceptedOwnerEvidence(true, header, a.BaselineFingerprint, at,
            new(scope, header.Policy, 1, "TEST-ONLY-TTL", 300, at, at.AddHours(1)),
            new(paymentId, false, "TEST-ONLY-PAYMENT", "1"), null, [publication], [], proofs, [reversal]);
        var set = new CampaignCompositionCandidateSet(true, [c]);
        var capacity = CapacitySnapshot(f);
        var accepted = CampaignAcceptedPlanPolicy.Evaluate(set, a, capacity, f.Policy, evidence, owner, StageBudget(), default);
        Assert.Equal(CampaignAcceptedPlanStatus.Prepared, accepted.Status);
        Assert.NotNull(accepted.Receipt);
        var fresh = CampaignAcceptedPlanPolicy.Revalidate(header, accepted.Receipt!.Hashes, set, a,
            capacity, f.Policy, evidence, owner, StageBudget(), default);
        Assert.Equal(CampaignAcceptedPlanStatus.Prepared, fresh.Status);
        Assert.True(fresh.Receipt!.Revalidated);
        Assert.NotNull(fresh.Receipt.ClaimEvidence);
        return new(f.Policy, fresh.Receipt);
    }
}
