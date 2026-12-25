using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    // Confirmation-only diagnostic: stream exact membership from its owning table in
    // the same transaction. Existing consent and historical scope bytes are unchanged.
    private async Task<string> ReadConditionSemanticFingerprintAsync(Guid campaignId, CancellationToken token)
    {
        var versions = await (from version in db.Set<PromotionVersion>().AsNoTracking()
                              join rule in db.Promotions.AsNoTracking() on version.PromotionId equals rule.PromotionId
                              where rule.CampaignId == campaignId && rule.RuleSchemaVersion == 1 && version.State == "draft"
                              select version.PromotionVersionId).ToArrayAsync(token);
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
        return CampaignConditionSemanticFingerprint.Combine(nodes.GroupBy(n => n.PromotionVersionId)
            .Select(group => CampaignConditionSemanticFingerprint.Compute(group.ToArray(), digests, quantities)));
    }
}
