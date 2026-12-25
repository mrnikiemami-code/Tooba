using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerSemanticFingerprintTests
{
    [Fact]
    public void Reidentified_customer_topology_is_equal_but_member_or_classification_change_is_material()
    {
        var classification = Guid.NewGuid();
        string Digest(string members, Guid group, bool exclude)
        {
            var includeRoot = Guid.NewGuid();
            var excludeRoot = Guid.NewGuid();
            var criterion = Guid.NewGuid();
            var side = exclude ? "exclude" : "include";
            var tree = new CampaignCustomerTreeDefinition("selected", [
                new(includeRoot, null, "include", 0, "group", "all"),
                new(excludeRoot, null, "exclude", 0, "group", "any"),
                new(criterion, exclude ? excludeRoot : includeRoot, side, 0, "direct_customer", "in"),
                new(group, includeRoot, "include", 1, "customer_group", "in"),
            ]);
            return CampaignCustomerSemanticFingerprint.Compute(tree, new Dictionary<Guid, string> { [criterion] = members });
        }
        var first = Digest("same-full-membership-digest", classification, false);
        Assert.Equal(first, Digest("same-full-membership-digest", classification, false));
        Assert.NotEqual(first, Digest("changed-full-membership-digest", classification, false));
        Assert.NotEqual(first, Digest("same-full-membership-digest", Guid.NewGuid(), false));
        Assert.NotEqual(first, Digest("same-full-membership-digest", classification, true));
    }

    [Fact]
    public void Versioned_economic_comparison_ignores_physical_revision_but_not_budget_or_scope()
    {
        var campaignId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);
        string Digest(long revision, string title, long cap, string scope, bool semantic = true)
        {
            var header = CampaignContractRevision.CreateDraft(Guid.NewGuid(), campaignId, revision, title,
                null, "IR", "IRR", now.AddDays(1), null, null, new string('0', 64), now);
            var limits = CampaignLimits.Create(header.RevisionId,
                new LimitsInput("limited", cap, null, null, "campaign", null, "auto", null, []), now);
            return CampaignContractFingerprint.Compute(scope, header, [], [], [], [], [], [], [], [],
                [], [], [], limits, [], [], [], semantic);
        }
        var first = Digest(1, "original", 100, "scope-a");
        Assert.Equal(first, Digest(2, "renamed", 100, "scope-a"));
        Assert.NotEqual(first, Digest(3, "original", 101, "scope-a"));
        Assert.NotEqual(first, Digest(3, "original", 100, "scope-b"));
        Assert.NotEqual(first, Digest(1, "original", 100, "scope-a", false));
        Assert.NotEqual(Digest(1, "original", 100, "scope-a", false),
            Digest(2, "renamed", 100, "scope-a", false));
    }
}
