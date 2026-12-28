using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private sealed record EligibilityRuleShape(Guid CampaignId, PromotionDefinition[] TypedRules, bool HasNonCanonicalRules);

    private sealed record EligibilitySnapshotMaterial(EligibilityHeader Header, EligibilityRule[] Rules,
        PromotionConditionSelectionSet[] ConditionSets, CampaignCustomerSelectionSet[] CustomerSets,
        bool HasNonCanonicalRules);

    // One relational read: all canonical definitions and at most one noncanonical sentinel.
    // This is transaction-local proof, not a cache; legacy history is never frozen as a typed rule.
    private async Task<EligibilityRuleShape> ReadEligibilityRuleShapeAsync(Guid campaignId, CancellationToken token)
    {
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null) throw ScopeRejected();
        var campaignRules = db.Promotions.AsNoTracking().Where(x => x.CampaignId == campaignId);
        var rows = await campaignRules.Where(x => x.RuleSchemaVersion == 1)
            .Concat(campaignRules.Where(x => x.RuleSchemaVersion != 1).OrderBy(x => x.PromotionId).Take(1))
            .OrderBy(x => x.PromotionId).ToArrayAsync(token);
        return new(campaignId, rows.Where(x => x.RuleSchemaVersion == 1).ToArray(),
            rows.Any(x => x.RuleSchemaVersion != 1));
    }

    // Confirmation and legacy recovery share the identical serialization and SQL copy path.
    // Callers must first verify the S11 terms inside their serializable transaction.
    private async Task<EligibilitySnapshotMaterial> FreezeEligibilityAsync(CampaignContractRevision revision,
        EligibilityRuleShape ruleShape, CancellationToken token)
    {
        var material = await BuildEligibilityMaterialAsync(revision, ruleShape, token);
        await PersistEligibilityMaterialAsync(material, token);
        return material;
    }

    private async Task<EligibilitySnapshotMaterial> BuildEligibilityMaterialAsync(CampaignContractRevision revision,
        EligibilityRuleShape ruleShape, CancellationToken token)
    {
        var id = revision.RevisionId;
        var campaign = revision.CampaignId;
        if (ruleShape.CampaignId != campaign) throw ScopeRejected();
        var rules = ruleShape.TypedRules;
        var ruleIds = rules.Select(x => x.PromotionId).ToArray();
        var versions = await db.Set<PromotionVersion>().AsNoTracking()
            .Where(x => ruleIds.Contains(x.PromotionId) && x.State == "draft").ToArrayAsync(token);
        if (versions.Select(v => v.PromotionId).Distinct().Count() != rules.Length || versions.Length != rules.Length)
            throw ScopeRejected();

        var versionIds = versions.Select(v => v.PromotionVersionId).ToArray();
        var nodes = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => versionIds.Contains(x.PromotionVersionId))
            .OrderBy(x => x.Depth).ThenBy(x => x.SortOrder).ThenBy(x => x.NodeId).ToArrayAsync(token);
        var nodeIds = nodes.Select(x => x.NodeId).ToArray();
        var quantities = await db.Set<PromotionConditionProductQuantity>().AsNoTracking()
            .Where(x => nodeIds.Contains(x.NodeId)).OrderBy(x => x.NodeId).ThenBy(x => x.ProductId).ToArrayAsync(token);
        var sets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(x => versionIds.Contains(x.PromotionVersionId)).OrderBy(x => x.NodeId).ToArrayAsync(token);
        var customers = await db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .Where(x => x.CampaignId == campaign).OrderBy(x => x.SelectionSetId).ToArrayAsync(token);
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .Where(x => x.CampaignId == campaign).Select(x => x.DefinitionJson).SingleOrDefaultAsync(token);

        var byNode = sets.ToDictionary(x => x.NodeId);
        foreach (var node in nodes.Where(n => n.IsMembershipPredicate))
        {
            if (!byNode.TryGetValue(node.NodeId, out var set) || set.PromotionVersionId != node.PromotionVersionId
                || set.MemberCount != node.MemberCount || set.ReferenceKind != node.MembershipReferenceFact)
                throw ScopeRejected();
        }

        var header = new EligibilityHeader
        {
            RevisionId = id, TermsFingerprint = revision.TermsFingerprint, RuleCount = rules.Length,
            RequiresPurchaseKey = CampaignCandidateRouting.RequiresPurchaseKey(versionIds, nodes),
            Audience = JsonSerializer.Serialize(new { Format = 1, Definition = tree, Sets = customers })
        };
        var frozen = new List<EligibilityRule>();
        var byRule = versions.ToDictionary(v => v.PromotionId);
        var byVersion = nodes.ToLookup(n => n.PromotionVersionId);
        var byProductNode = quantities.ToLookup(q => q.NodeId);
        var versionSets = sets.ToLookup(x => x.PromotionVersionId);
        foreach (var rule in rules)
        {
            var version = byRule[rule.PromotionId];
            var key = version.PromotionVersionId;
            frozen.Add(new EligibilityRule
            {
                RevisionId = id, PromotionId = rule.PromotionId, PromotionVersionId = key,
                VersionNumber = version.VersionNumber,
                Payload = JsonSerializer.Serialize(new
                {
                    Format = 1, version.Revision, rule.SellerPartyId, rule.Market, rule.Currency,
                    rule.SalesChannel, rule.EffectiveFrom, rule.EffectiveTo,
                    Nodes = byVersion[key], Sets = versionSets[key],
                    Quantities = byVersion[key].SelectMany(n => byProductNode[n.NodeId])
                })
            });
        }
        return new(header, frozen.ToArray(), sets, customers, ruleShape.HasNonCanonicalRules);
    }

    private async Task PersistEligibilityMaterialAsync(EligibilitySnapshotMaterial material, CancellationToken token)
    {
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null) throw ScopeRejected();
        var id = material.Header.RevisionId;
        var sets = material.ConditionSets;
        var customers = material.CustomerSets;
        db.Add(material.Header);
        db.AddRange(material.Rules);
        await db.SaveChangesAsync(token);
        var expected = sets.Select(x => (Kind: "condition", x.SelectionSetId, x.MemberCount))
            .Concat(customers.Select(x => (Kind: "customer", x.SelectionSetId, x.MemberCount))).ToArray();
        if (expected.Length == 0) return;
        var conditionIds = sets.Select(x => x.SelectionSetId).ToArray();
        var customerIds = customers.Select(x => x.SelectionSetId).ToArray();
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.eligibility_members (revision_id, kind, selection_set_id, reference_id)
                SELECT {id}, 'condition', selection_set_id, reference_id
                FROM promotion.promotion_condition_members WHERE selection_set_id = ANY({conditionIds})
                UNION ALL
                SELECT {id}, 'customer', selection_set_id, customer_user_id
                FROM promotion.campaign_customer_selection_members WHERE selection_set_id = ANY({customerIds})
                """, token);
        }
        else
        {
            var items = await db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => conditionIds.Contains(x.SelectionSetId)).ToArrayAsync(token);
            var buyers = await db.Set<CampaignCustomerSelectionMember>().AsNoTracking()
                .Where(x => customerIds.Contains(x.SelectionSetId)).ToArrayAsync(token);
            db.AddRange(items.Select(x => new EligibilityMember { RevisionId = id, Kind = "condition",
                SelectionSetId = x.SelectionSetId, ReferenceId = x.ReferenceId }));
            db.AddRange(buyers.Select(x => new EligibilityMember { RevisionId = id, Kind = "customer",
                SelectionSetId = x.SelectionSetId, ReferenceId = x.CustomerUserId }));
            await db.SaveChangesAsync(token);
        }

        var actual = await db.Set<EligibilityMember>().AsNoTracking().Where(x => x.RevisionId == id)
            .GroupBy(x => new { x.Kind, x.SelectionSetId })
            .Select(g => new { g.Key.Kind, g.Key.SelectionSetId, Count = g.Count() }).ToArrayAsync(token);
        var counts = actual.ToDictionary(x => (x.Kind, x.SelectionSetId), x => x.Count);
        if (expected.Any(x => counts.GetValueOrDefault((x.Kind, x.SelectionSetId)) != x.MemberCount))
            throw ScopeRejected();
    }
}
