using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class TypedBundleScopeTests
{
    [Fact]
    public void Canonical_paid_bundle_leaf_retains_two_revisions_of_same_identity_and_rejects_overflow()
    {
        var bundle = Guid.NewGuid();
        var operands = new PromotionBundleRevisionOperands([new(bundle, 2), new(bundle, 1)]);
        var version = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "any", now);
        var node = PromotionConditionNode.CreateBundleRevisions(Guid.NewGuid(), version, root, 0, operands, now);
        Assert.Equal(PromotionConditionNode.BundleRevisionFamily, node.PredicateFamily);
        Assert.Equal(PromotionConditionNode.BundleRevisionFact, node.PredicateFact);
        Assert.False(node.IsMembershipPredicate);
        Assert.Equal(0, node.MemberCount);
        Assert.Equal(new[] { new ScopedBundleKey(bundle, 1), new ScopedBundleKey(bundle, 2) },
            PromotionBundleRevisionOperands.FromCodes(node.ReferenceCodes).Keys);
        var sixty = new PromotionBundleRevisionOperands(Enumerable.Range(1, 60)
            .Select(x => new ScopedBundleKey(bundle, x)).ToArray());
        Assert.Equal(60, sixty.ToCodes().Length);
        Assert.Throws<ContractOperationException>(() => new PromotionBundleRevisionOperands(
            [.. sixty.Keys, new(bundle, 61)]).ToCodes());
        Assert.Throws<ContractOperationException>(() => new PromotionBundleRevisionOperands([new(bundle, 1), new(bundle, 1)]).ToCodes());
        Assert.Throws<ContractOperationException>(() => new PromotionBundleRevisionOperands([new(Guid.Empty, 1)]).ToCodes());
        Assert.Throws<ContractOperationException>(() => PromotionBundleRevisionOperands.FromCodes([$"{bundle:D}@01"]));
        Assert.Throws<ContractOperationException>(() => PromotionBundleRevisionOperands.FromCodes([$"{bundle:D}@9223372036854775808"]));
        Assert.Throws<ContractOperationException>(() => PromotionBundleRevisionOperands.FromCodes([$"{bundle:D}"]));
        Assert.Throws<ContractOperationException>(() => PromotionBundleRevisionOperands.FromCodes([]));
        var invalidParent = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateBundleRevisions(
            Guid.NewGuid(), version, invalidParent, 0, operands, now));
    }

    [Fact]
    public void Frozen_condition_summary_must_match_the_exact_versioned_bundle_operands()
    {
        var bundle = Guid.NewGuid();
        var version = Guid.NewGuid();
        var rule = Guid.NewGuid();
        var node = Guid.NewGuid();
        var operands = new PromotionBundleRevisionOperands([new(bundle, 1), new(bundle, 2)]);
        var leaf = new CampaignParticipationConditionNode("predicate", "in", false,
            PromotionConditionNode.BundleRevisionFact, false, 2, [], BundleRevisions: operands);
        var root = new CampaignParticipationConditionNode("group", "any", false, null, false, 2, [leaf]);
        var summary = new CampaignParticipationConditionSummary("conditions", root);
        var material = $"rv|{version:D}|{rule:D}|1|draft|2\nrn|{node:D}|{version:D}|-\n"
            + string.Concat(operands.ToCodes().Select(code => $"bk1|{node:D}|{code}\n"));
        Assert.True(CampaignConsentScopeStore.HasCompleteConditions(summary, material, "USD"));
        Assert.False(CampaignConsentScopeStore.HasCompleteConditions(summary with
            { Root = root with { Children = [leaf with { BundleRevisions = new([new(bundle, 1), new(bundle, 3)]) }] } },
            material, "USD"));
        Assert.False(CampaignConsentScopeStore.HasCompleteConditions(summary with
            { Root = root with { Children = [leaf with { BundleRevisions = null }] } }, material, "USD"));
        Assert.False(CampaignConsentScopeStore.HasCompleteConditions(summary with
            { Root = root with { Children = [leaf with { Excluding = true }] } }, material, "USD"));
        Assert.False(CampaignConsentScopeStore.HasCompleteConditions(summary, "", "USD"));
        Assert.True(CampaignConsentScopeStore.HasCompleteConditions(new("all_items", null), "", "USD"));
    }

    [Fact]
    public void Semantic_fingerprint_is_order_independent_but_exact_revision_sensitive()
    {
        var bundle = Guid.NewGuid();
        string Fingerprint(long second, bool reverse)
        {
            var version = Guid.NewGuid();
            var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "any", DateTimeOffset.UtcNow);
            var keys = new[] { new ScopedBundleKey(bundle, 1), new ScopedBundleKey(bundle, second) };
            var node = PromotionConditionNode.CreateBundleRevisions(Guid.NewGuid(), version, root, 0,
                new(reverse ? keys.Reverse().ToArray() : keys), DateTimeOffset.UtcNow);
            return CampaignConditionSemanticFingerprint.Compute([root, node], new Dictionary<Guid, string>(),
                new Dictionary<Guid, PromotionProductQuantityOperands>());
        }
        Assert.Equal(Fingerprint(2, false), Fingerprint(2, true));
        Assert.NotEqual(Fingerprint(2, false), Fingerprint(3, false));
    }
}
