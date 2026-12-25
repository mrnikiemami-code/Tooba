using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    // Confirmation-only diagnostic: stream exact membership from its owning table in
    // the same transaction. Existing consent and historical scope bytes are unchanged.
    private async Task<(string Conditions, string Rules)> ReadConditionSemanticFingerprintAsync(Guid campaignId, CancellationToken token)
    {
        var draftRules = await (from version in db.Set<PromotionVersion>().AsNoTracking()
                              join rule in db.Promotions.AsNoTracking() on version.PromotionId equals rule.PromotionId
                              where rule.CampaignId == campaignId && rule.RuleSchemaVersion == 1 && version.State == "draft"
                              select new { VersionId = version.PromotionVersionId, Rule = rule }).ToArrayAsync(token);
        var versions = draftRules.Select(x => x.VersionId).ToArray();
        var nodes = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(n => versions.Contains(n.PromotionVersionId)).ToArrayAsync(token);
        var quantities = await ReadProductQuantityOperandsAsync(nodes.Where(n =>
            n.PredicateFamily == PromotionConditionNode.ProductQuantityFamily).ToArray(), token);
        var sets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(s => versions.Contains(s.PromotionVersionId)).ToArrayAsync(token);
        if (sets.GroupBy(s => s.NodeId).Any(g => g.Count() != 1)) throw ScopeRejected();
        var byNode = sets.ToDictionary(s => s.NodeId);
        var digests = new Dictionary<Guid, string>();
        foreach (var node in nodes.Where(n => n.IsMembershipPredicate))
        {
            if (!byNode.TryGetValue(node.NodeId, out var set)
                || set.ReferenceKind != node.MembershipReferenceFact || set.MemberCount != node.MemberCount)
                throw ScopeRejected();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var count = 0;
            await foreach (var id in db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(m => m.SelectionSetId == set.SelectionSetId).OrderBy(m => m.ReferenceId)
                .Select(m => m.ReferenceId).AsAsyncEnumerable().WithCancellation(token))
            {
                if (id == Guid.Empty || ++count > set.MemberCount) throw ScopeRejected();
                hash.AppendData(Encoding.ASCII.GetBytes(id.ToString("D")));
            }
            if (count != set.MemberCount) throw ScopeRejected();
            digests.Add(node.NodeId, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        var trees = nodes.GroupBy(n => n.PromotionVersionId).ToDictionary(group => group.Key,
            group => CampaignConditionSemanticFingerprint.Compute(group.ToArray(), digests, quantities));
        var conditions = CampaignConditionSemanticFingerprint.Combine(trees.Values);
        // Keep each rule's actual business predicates/header paired with its structural tree.
        // The original condition-only v1 digest is unchanged.
        var ruleTerms = draftRules.Select(row =>
        {
            var rule = row.Rule;
            return JsonSerializer.Serialize(new
            {
                rule.RuleSchemaVersion, rule.Status, rule.Priority, EffectiveFrom = rule.EffectiveFrom,
                rule.EffectiveTo, rule.StackingPolicy, rule.DiscountKind, rule.PercentageRate,
                rule.FixedAmount, rule.FixedAmountCurrency, rule.CouponCode, rule.OfferId,
                rule.CatalogVariantId, rule.CategoryId, rule.SellerPartyId, rule.Market,
                rule.SalesChannel, rule.Currency, rule.CustomerPartyId, rule.OrganizationPartyId,
                rule.MinimumQuantity, rule.MinimumSubtotal, Tree = trees.GetValueOrDefault(row.VersionId),
            });
        });
        return (conditions, CampaignConditionSemanticFingerprint.Combine(ruleTerms));
    }
}
