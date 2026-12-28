using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    public async Task<CampaignEligibilityRecoveryResult> RecoverAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid revisionId, long expectedCampaignRevision, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (revisionId == Guid.Empty || expectedCampaignRevision < 1 || db.ChangeTracker.HasChanges()
            || (db.ActiveCampaignWorkspaceTransaction is null && db.Database.CurrentTransaction is not null)) Invalid();
        await guard.EnsureCanMutateAsync(token);
        var ownerCommerce = commerce ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.RecoveryCommerceUnresolved);
        var context = EligibilityCommerceScope.Require(ownerCommerce);
        CampaignEligibilityRecoveryResult Result(string status, string? reason = null) =>
            new(scope.Campaign.CampaignId, revisionId, status) { Reason = reason };
        try
        {
            await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.Serializable, token,
                protectBorrowedWritesWith: ids);
            var campaign = await RequireCampaignAsync(scope.Campaign, false, token);
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
            if (campaign.Revision != expectedCampaignRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            if (db.Database.IsNpgsql())
            {
                // Authoring advances this same campaign row. Lock only after exact owner authorization
                // so a successor cannot appear while the legacy snapshot is being copied.
                var locked = await db.Set<CommercialCampaign>().FromSqlInterpolated($"""
                    SELECT * FROM promotion.commercial_campaigns WHERE campaign_id = {campaign.CampaignId} FOR UPDATE
                    """).AsNoTracking().ToArrayAsync(token);
                if (locked.Length != 1 || locked[0].Revision != expectedCampaignRevision
                    || locked[0].SellerPartyId != campaign.SellerPartyId)
                    throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            }

            var revision = await db.Set<CampaignContractRevision>().AsNoTracking()
                .Where(r => r.CampaignId == campaign.CampaignId).OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefaultAsync(token);
            // Never recover a predecessor, a draft, or an ended/withdrawn version.
            if (revision is null || revision.RevisionId != revisionId
                || !HasMatchingRecoveryHeader(campaign, revision, grant, context.Edition.Edition))
                return Result("RECONFIRM_REQUIRED");
            var confirmation = await db.Set<CampaignContractTransition>().AsNoTracking()
                .Where(t => t.RevisionId == revisionId && t.ToStatus == CampaignContractLifecycles.Confirmed)
                .ToArrayAsync(token);
            if (confirmation.Length != 1 || confirmation[0].FromStatus != CampaignContractLifecycles.Draft
                || confirmation[0].TermsFingerprint != revision.TermsFingerprint
                || confirmation[0].OccurredAt != revision.ConfirmedAt)
                return Result("RECONFIRM_REQUIRED");

            try
            {
                // Verify the entire durable S11 contract, not a caller digest or the current pricing/catalog.
                var ruleShape = await ReadEligibilityRuleShapeAsync(campaign.CampaignId, token);
                var scopeMaterial = await BuildScopeMaterialAsync(campaign.CampaignId, token, ruleShape);
                var document = await ReadDocumentAsync(revision, token, verifyFingerprint: true, verifiedScopeMaterial: scopeMaterial);
                if (ruleShape.HasNonCanonicalRules) return Result("RECONFIRM_REQUIRED");
                var material = await BuildEligibilityMaterialAsync(revision, ruleShape, token);
                // A historical S11 campaign with zero authored rules has no canonical rule/version
                // to freeze. Only a normally authored successor with an explicit rule can resolve it.
                if (material.Rules.Length == 0 && material.Header.RuleCount == 0)
                    return Result("RECONFIRM_REQUIRED", "RULE_AUTHORING_REQUIRED");
                if (!ValidRecoveryMaterial(material, revision)
                    || !await ValidateRecoverySourceMembersAsync(material, token)
                    || !await VerifyRecoveryConsentAsync(campaign, revision, document, scopeMaterial, context.Edition.Edition, token))
                    return Result("RECONFIRM_REQUIRED");

                var existing = await db.Set<EligibilityHeader>().AsNoTracking()
                    .SingleOrDefaultAsync(h => h.RevisionId == revisionId, token);
                var status = "RECOVERED";
                if (existing is not null)
                {
                    // A retry is a no-op only for equal immutable content and exact memberships.
                    if (!await SameRecoverySnapshotAsync(existing, material, token))
                        return Result("RECONFIRM_REQUIRED");
                    status = "ALREADY_PRESENT";
                }
                else
                {
                    if (await db.Set<EligibilityRule>().AnyAsync(r => r.RevisionId == revisionId, token)
                        || await db.Set<EligibilityMember>().AnyAsync(m => m.RevisionId == revisionId, token))
                        return Result("RECONFIRM_REQUIRED");
                    await PersistEligibilityMaterialAsync(material, token);
                    if (!await SameRecoverySnapshotAsync(material.Header, material, token)) throw ScopeRejected();
                }

                var rewardRecovered = await RecoverRewardAsync(revision, material, document, token);
                if (!ReferenceEquals(context, ownerCommerce.Current))
                    throw new InvalidOperationException(EligibilityInvariantDiagnostics.RecoveryCommerceChanged);
                await tx.CommitAsync(token);
                // Preserve the existing S12 recovery status; missing historical economics is not a reward grant.
                return Result(status, rewardRecovered ? null : "REWARD_RECONFIRM_REQUIRED");
            }
            catch (Exception ex) when (ex is ContractOperationException or JsonException or ArgumentException or OverflowException)
            {
                // Disposing rolls back the owned transaction or the borrowed operation's savepoint,
                // even if the copy had already begun.
                return Result("RECONFIRM_REQUIRED");
            }
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation })
        {
            // Never retry a stale command against a successor; the caller may reread and retry explicitly.
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    private static bool HasMatchingRecoveryHeader(CommercialCampaign campaign, CampaignContractRevision revision,
        CampaignCustomerDirectoryGrant grant, ToobaEdition installation)
    {
        if (revision.Lifecycle is not (CampaignContractLifecycles.Confirmed or CampaignContractLifecycles.Published
                or CampaignContractLifecycles.Active)
            || revision.ContractVersion != 1 || revision.RevisionNumber < 1 || revision.ConfirmedAt is null
            || revision.EndedAt is not null || revision.WithdrawnAt is not null || revision.SupersededAt is not null
            || revision.Lifecycle != CampaignContractLifecycles.Confirmed && revision.PublishedAt is null
            || revision.Lifecycle == CampaignContractLifecycles.Active && revision.ActivatedAt is null
            || campaign.SellerPartyId != revision.SellerPartyId || campaign.Market != revision.Market
            || campaign.Name != revision.Name || campaign.EffectiveFrom != revision.EffectiveFrom
            || campaign.EffectiveTo != revision.EffectiveTo
            || grant.Market is not null && revision.Market != grant.Market
            || revision.TermsFingerprint.Length != 64 || revision.TermsFingerprint == ZeroFingerprint
            || revision.TermsFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            return false;
        if (installation == ToobaEdition.Marketplace && campaign.SellerPartyId is null)
            return campaign.Status == CampaignStatuses.Confirmed && campaign.ConfirmedRevision == revision.RevisionNumber
                && campaign.ParticipationDeadline == revision.ParticipationDeadline
                && campaign.ParticipationFingerprint == revision.TermsFingerprint;
        // S11 uses BumpRevision (not ConfirmContract) in the no-participation route.
        return campaign.Status == CampaignStatuses.Draft && campaign.ConfirmedRevision is null
            && campaign.ParticipationDeadline is null && campaign.ParticipationFingerprint is null;
    }

    private static bool ValidRecoveryMaterial(EligibilitySnapshotMaterial material, CampaignContractRevision revision)
    {
        // RuleCount == 0 existed in S11, but no real rule/version identity exists for S12/S13.
        if (material.Rules.Length == 0 || material.Header.RuleCount != material.Rules.Length
            || material.Rules.Select(r => r.PromotionVersionId).Distinct().Count() != material.Rules.Length
            || material.ConditionSets.Select(s => s.SelectionSetId).Distinct().Count() != material.ConditionSets.Length
            || material.CustomerSets.Select(s => s.SelectionSetId).Distinct().Count() != material.CustomerSets.Length)
            return false;
        foreach (var rule in material.Rules)
        {
            var decoded = EligibilityRuleDecoder.Decode(rule);
            if (rule.PromotionId == Guid.Empty || rule.PromotionVersionId == Guid.Empty || rule.VersionNumber < 1
                || decoded is null || decoded.SellerPartyId != revision.SellerPartyId
                || decoded.Market is not null && revision.Market is not null && decoded.Market != revision.Market
                || decoded.Currency is not null && decoded.Currency != revision.Currency
                || decoded.EffectiveTo is { } end && end <= decoded.EffectiveFrom
                || !HasRecoveryTree(decoded.Nodes)) return false;
            foreach (var node in decoded.Nodes.Where(n => n.IsMembershipPredicate))
            {
                var set = material.ConditionSets.SingleOrDefault(s => s.NodeId == node.NodeId);
                if (set is null || set.Revision < 1 || set.MemberCount < 1 || set.MemberCount > set.MaximumMembers
                    || set.NodeDepth != node.Depth || set.PromotionVersionId != rule.PromotionVersionId) return false;
            }
        }
        using var audience = JsonDocument.Parse(material.Header.Audience);
        var definition = audience.RootElement.GetProperty("Definition");
        var tree = definition.ValueKind == JsonValueKind.Null ? null :
            CampaignCustomerTargetTree.Validate(JsonSerializer.Deserialize<CampaignCustomerTreeDefinition>(
                definition.GetString()!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!);
        return material.CustomerSets.Select(s => (s.CriterionId, s.Side)).Distinct().Count() == material.CustomerSets.Length
            && material.CustomerSets.All(s => s.CampaignId == revision.CampaignId && s.Revision > 0
                && s.SelectionSetId != Guid.Empty && s.MemberCount is >= 0 and <= CampaignCustomerSelectionSet.MaximumMembers
                && tree is not null && tree.Nodes.Any(n => n.Id == s.CriterionId && n.Side == s.Side && n.Kind == "direct_customer"));
    }

    private static bool HasRecoveryTree(PromotionConditionNode[] nodes)
    {
        var roots = nodes.Where(n => n.ParentNodeId is null).ToArray();
        if (roots.Length != 1 || roots[0].Depth != 1 || roots[0].NodeKind != "group"
            || nodes.Length > PromotionVersion.MaxConditionNodes) return false;
        var root = roots[0];
        var children = nodes.ToLookup(n => n.ParentNodeId);
        var top = children[root.NodeId].OrderBy(n => n.SortOrder).ToArray();
        var envelope = root.GroupOperator == "all" && top.Length == 2 && top[0].SortOrder == 0
            && top[1].SortOrder == 1 && top.All(n => n.NodeKind == "group");
        var visited = new HashSet<Guid>();
        bool Visit(PromotionConditionNode n)
        {
            if (!visited.Add(n.NodeId)) return false;
            var group = children[n.NodeId].ToArray();
            if (n.NodeKind == "predicate") return group.Length == 0;
            if (n.NodeKind != "group" || n.GroupOperator is not ("all" or "any" or "not")
                || n.GroupOperator == "not" && group.Length != 1
                || group.Select(c => c.SortOrder).Distinct().Count() != group.Length) return false;
            if (group.Length == 0)
                return n.GroupOperator == "all" && (nodes.Length == 1 && n.NodeId == root.NodeId
                    || envelope && n.ParentNodeId == root.NodeId);
            return group.All(c => c.Depth == n.Depth + 1 && Visit(c));
        }
        return Visit(root) && visited.Count == nodes.Length;
    }

    private async Task<bool> ValidateRecoverySourceMembersAsync(EligibilitySnapshotMaterial material, CancellationToken token)
    {
        if (!db.Database.IsNpgsql() && (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
            || material.ConditionSets.Sum(s => (long)s.MemberCount) + material.CustomerSets.Sum(s => (long)s.MemberCount) > 2000))
            return false;
        var conditionIds = material.ConditionSets.Select(s => s.SelectionSetId).ToArray();
        var customerIds = material.CustomerSets.Select(s => s.SelectionSetId).ToArray();
        var conditions = db.Set<PromotionConditionMember>().AsNoTracking().Where(m => conditionIds.Contains(m.SelectionSetId));
        var customers = db.Set<CampaignCustomerSelectionMember>().AsNoTracking().Where(m => customerIds.Contains(m.SelectionSetId));
        if (await conditions.AnyAsync(m => m.ReferenceId == Guid.Empty, token)
            || await customers.AnyAsync(m => m.CustomerUserId == Guid.Empty, token)) return false;
        var conditionCounts = await conditions.GroupBy(m => m.SelectionSetId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, token);
        var customerCounts = await customers.GroupBy(m => m.SelectionSetId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, token);
        return material.ConditionSets.All(s => conditionCounts.GetValueOrDefault(s.SelectionSetId) == s.MemberCount)
            && material.CustomerSets.All(s => customerCounts.GetValueOrDefault(s.SelectionSetId) == s.MemberCount);
    }

    private async Task<bool> SameRecoverySnapshotAsync(EligibilityHeader existing, EligibilitySnapshotMaterial expected,
        CancellationToken token)
    {
        var id = existing.RevisionId;
        if (existing.RevisionId != expected.Header.RevisionId || existing.TermsFingerprint != expected.Header.TermsFingerprint || existing.RuleCount != expected.Header.RuleCount
            || existing.RequiresPurchaseKey != expected.Header.RequiresPurchaseKey
            || !JsonNode.DeepEquals(JsonNode.Parse(existing.Audience), JsonNode.Parse(expected.Header.Audience))) return false;
        var rules = await db.Set<EligibilityRule>().AsNoTracking().Where(r => r.RevisionId == id).ToArrayAsync(token);
        var byRule = rules.ToDictionary(r => r.PromotionId);
        if (rules.Length != expected.Rules.Length || expected.Rules.Any(r => !byRule.TryGetValue(r.PromotionId, out var found)
            || found.PromotionVersionId != r.PromotionVersionId || found.VersionNumber != r.VersionNumber
            || !JsonNode.DeepEquals(JsonNode.Parse(found.Payload), JsonNode.Parse(r.Payload)))) return false;

        var conditionIds = expected.ConditionSets.Select(s => s.SelectionSetId).ToArray();
        var customerIds = expected.CustomerSets.Select(s => s.SelectionSetId).ToArray();
        var conditions = db.Set<PromotionConditionMember>().AsNoTracking().Where(m => conditionIds.Contains(m.SelectionSetId));
        var customers = db.Set<CampaignCustomerSelectionMember>().AsNoTracking().Where(m => customerIds.Contains(m.SelectionSetId));
        var frozen = db.Set<EligibilityMember>().AsNoTracking().Where(m => m.RevisionId == id);
        // SQL anti-joins in both directions: count equality alone cannot prove identical membership.
        return !await conditions.AnyAsync(m => !frozen.Any(f => f.Kind == "condition" && f.SelectionSetId == m.SelectionSetId
                && f.ReferenceId == m.ReferenceId), token)
            && !await customers.AnyAsync(m => !frozen.Any(f => f.Kind == "customer" && f.SelectionSetId == m.SelectionSetId
                && f.ReferenceId == m.CustomerUserId), token)
            && !await frozen.AnyAsync(f => f.Kind == "condition"
                ? !conditions.Any(m => f.SelectionSetId == m.SelectionSetId && f.ReferenceId == m.ReferenceId)
                : f.Kind != "customer" || !customers.Any(m => f.SelectionSetId == m.SelectionSetId && f.ReferenceId == m.CustomerUserId), token);
    }
}
