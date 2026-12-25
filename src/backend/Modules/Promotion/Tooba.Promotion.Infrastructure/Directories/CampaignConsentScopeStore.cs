using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Owns the immutable authored scope copy; all writes join the contract confirmation transaction.</summary>
internal static class CampaignConsentScopeStore
{
    internal sealed record Metadata(IReadOnlyList<CampaignParticipationScopeGroup> Groups,
        CampaignParticipationConditionSummary Conditions,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ConditionSemanticFingerprint = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SemanticTermsFingerprint = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrencyDecimalPlaces = null);

    internal static async Task FreezeAsync(PromotionDbContext db, CampaignContractRevision revision,
        string scopeMaterial, IReadOnlyList<CampaignParticipationScopeGroup> groups,
        CampaignParticipationConditionSummary conditions, CancellationToken token, string? conditionSemanticFingerprint = null,
        string? semanticTermsFingerprint = null, int? currencyDecimalPlaces = null)
    {
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null) throw Conflict();
        if (groups.Sum(g => g.Ids.Count) > 20
            || await db.Set<CampaignConsentScopeSnapshot>().AnyAsync(x => x.RevisionId == revision.RevisionId, token))
            throw Conflict();
        var references = groups.SelectMany(g => (g.Selections ?? []).Select(s => (g.Kind, Reference: s))).ToArray();
        if (references.Select(r => r.Reference.SelectionSetId).Distinct().Count() != references.Length)
            throw Conflict();
        if (!HasCompleteConditions(conditions, scopeMaterial, revision.Currency)) throw Conflict();
        var revisionId = revision.RevisionId;
        var header = CampaignConsentScopeSnapshot.Create(revisionId, revision.TermsFingerprint,
            scopeMaterial, JsonSerializer.Serialize(new Metadata(groups, conditions, conditionSemanticFingerprint, semanticTermsFingerprint, currencyDecimalPlaces)));
        db.Add(header);
        await db.SaveChangesAsync(token);

        foreach (var entry in references)
        {
            var reference = entry.Reference;
            var selection = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
                .SingleOrDefaultAsync(x => x.SelectionSetId == reference.SelectionSetId, token);
            if (selection is null || selection.NodeId != reference.NodeId || selection.Revision != reference.SetRevision
                || selection.ReferenceKind != entry.Kind || selection.MemberCount != reference.MemberCount
                || reference.MemberCount <= 0) throw Conflict();
            var source = db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => x.SelectionSetId == reference.SelectionSetId);
            if (await source.AnyAsync(x => x.ReferenceId == Guid.Empty, token)) throw Conflict();
            if (db.Database.IsRelational())
            {
                var copied = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO promotion.campaign_consent_scope_members (revision_id, selection_set_id, reference_id)
                    SELECT {revisionId}, selection_set_id, reference_id
                    FROM promotion.promotion_condition_members
                    WHERE selection_set_id = {reference.SelectionSetId}
                    """, token);
                if (copied != reference.MemberCount) throw Conflict();
            }
            else
            {
                // Existing small EF InMemory behavior fixtures only. The production provider always copies in SQL.
                if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
                    || reference.MemberCount > 2000) throw Conflict();
                var ids = await source.Select(x => x.ReferenceId).ToArrayAsync(token);
                if (ids.Length != reference.MemberCount) throw Conflict();
                db.AddRange(ids.Select(id => CampaignConsentScopeMember.Create(revisionId, reference.SelectionSetId, id)));
                await db.SaveChangesAsync(token);
            }
            var frozen = db.Set<CampaignConsentScopeMember>().AsNoTracking()
                .Where(x => x.RevisionId == revisionId && x.SelectionSetId == reference.SelectionSetId);
            // Count alone cannot detect a same-count replacement. Both anti-joins are executed
            // in the same transaction as the copy (SQL on the production provider).
            if (await frozen.CountAsync(token) != reference.MemberCount
                || await source.AnyAsync(x => !frozen.Any(y => y.ReferenceId == x.ReferenceId), token)
                || await frozen.AnyAsync(x => !source.Any(y => y.ReferenceId == x.ReferenceId), token))
                throw Conflict();
        }
    }

    internal static Metadata ReadMetadata(CampaignConsentScopeSnapshot snapshot)
    {
        try
        {
            var metadata = JsonSerializer.Deserialize<Metadata>(snapshot.MetadataJson);
            if (metadata?.Groups is null || metadata.Conditions is null
                || metadata.Groups.Any(g => g.Ids is null || g.Ids.Any(id => id == Guid.Empty))
                || metadata.Groups.Sum(g => g.Ids.Count) > 20) throw Conflict();
            var references = metadata.Groups.SelectMany(g => g.Selections ?? []).ToArray();
            if (references.Any(r => r.SelectionSetId == Guid.Empty || r.NodeId == Guid.Empty
                    || r.SetRevision < 1 || r.MemberCount < 1)
                || references.Select(r => r.SelectionSetId).Distinct().Count() != references.Length)
                throw Conflict();
            return metadata;
        }
        catch (JsonException)
        {
            throw Conflict();
        }
    }

    // The original hashed scope material is never rewritten. Verify the typed summary against
    // its version-tagged operands before any new agreement; old historical reads stay available.
    internal static bool HasCompleteConditions(CampaignParticipationConditionSummary conditions,
        string scopeMaterial, string currency)
    {
        var quantities = new List<string>();
        var productIds = new HashSet<Guid>();
        var prices = new List<string>();
        var bundleLeaves = new List<string>();
        string Dec(decimal? amount) => amount?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "-";
        bool Visit(CampaignParticipationConditionNode node)
        {
            if (node.Children is null || node.MemberCount < 0) return false;
            if (node.Kind == "group")
                return node.ProductQuantities is null && node.SalePrice is null && node.BundleRevisions is null && node.Fact is null
                    && node.Operator is ("all" or "any" or "not")
                    && (node.Operator == "all" || node.Children.Count > 0)
                    && (node.Operator != "not" || node.Children.Count == 1)
                    && node.Children.All(child => child is not null && Visit(child));
            if (node.Kind != "predicate" || node.Children.Count != 0 || node.Fact is null || node.Operator is null)
                return false;
            if (node.Fact == PromotionConditionNode.ProductQuantityFact)
            {
                if (node.ProductQuantities is not { } operands || node.Operator != "gte" || node.SalePrice is not null || node.BundleRevisions is not null)
                    return false;
                operands.RequireValid();
                if (operands.Rows.Count != node.MemberCount) return false;
                productIds.UnionWith(operands.Rows.Select(row => row.ProductId));
                quantities.Add(string.Join(";", operands.Rows.Select(row =>
                    row.ProductId.ToString("D") + "|" + row.RequiredQuantity.ToString(CultureInfo.InvariantCulture))
                    .OrderBy(x => x, StringComparer.Ordinal)));
            }
            else if (node.Fact == PromotionConditionNode.SalePriceFact)
            {
                if (node.SalePrice is not { } term || node.ProductQuantities is not null || node.BundleRevisions is not null) return false;
                var price = term.ToDomain();
                if (!price.IsValidFor(currency) || price.Operator != node.Operator) return false;
                prices.Add(string.Join("|", price.Operator, Dec(price.Threshold), Dec(price.UpperThreshold), price.Currency));
            }
            else if (node.Fact == PromotionConditionNode.BundleRevisionFact)
            {
                if (node.BundleRevisions is not { } bundles || node.Operator != "in" || node.Excluding
                    || node.IncludeDescendants || node.ProductQuantities is not null || node.SalePrice is not null)
                    return false;
                var codes = bundles.ToCodes();
                if (codes.Length != node.MemberCount) return false;
                bundleLeaves.Add(string.Join(";", codes.OrderBy(x => x, StringComparer.Ordinal)));
            }
            else if (node.ProductQuantities is not null || node.SalePrice is not null || node.BundleRevisions is not null) return false;
            return true;
        }
        try
        {
            if (conditions.Mode == "all_items" ? conditions.Root is not null
                : conditions.Mode != "conditions" || conditions.Root is null || !Visit(conditions.Root)) return false;
            if (productIds.Count > 0 && (conditions.ProductLabels is null
                || !conditions.ProductLabels.Values.Any(map => map is not null && map.Keys.ToHashSet().SetEquals(productIds)
                    && map.Values.All(name => !string.IsNullOrWhiteSpace(name))))) return false;
            var lines = scopeMaterial.Split('\n').Select(line => line.Split('|')).ToArray();
            // The historical material includes all rule versions, but this summary is the
            // one confirmed draft version. Do not demand superseded operands in the letter.
            var drafts = lines.Where(x => x.Length == 6 && x[0] == "rv" && x[4] == "draft")
                .Select(x => x[1]).ToHashSet(StringComparer.Ordinal);
            var draftNodes = lines.Where(x => x.Length > 3 && x[0] == "rn" && drafts.Contains(x[2]))
                .Select(x => x[1]).ToHashSet(StringComparer.Ordinal);
            var expectedQuantities = lines.Where(x => x.Length == 4 && x[0] == "pq1" && draftNodes.Contains(x[1]))
                .GroupBy(x => x[1]).Select(group => string.Join(";", group.Select(x => x[2] + "|" + x[3])
                    .OrderBy(x => x, StringComparer.Ordinal))).OrderBy(x => x, StringComparer.Ordinal);
            var expectedPrices = lines.Where(x => x.Length == 6 && x[0] == "sp1" && draftNodes.Contains(x[1]))
                .Select(x => string.Join("|", x.Skip(2))).OrderBy(x => x, StringComparer.Ordinal);
            var expectedBundleLeaves = lines.Where(x => x.Length == 3 && x[0] == "bk1" && draftNodes.Contains(x[1]))
                .GroupBy(x => x[1]).Select(g => string.Join(";", g.Select(x => x[2]).OrderBy(x => x, StringComparer.Ordinal)))
                .OrderBy(x => x, StringComparer.Ordinal);
            return quantities.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(expectedQuantities)
                && prices.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(expectedPrices)
                && bundleLeaves.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(expectedBundleLeaves);
        }
        catch (ContractOperationException)
        {
            return false;
        }
    }

    private static ContractOperationException Conflict() =>
        new(PromotionErrorCodes.AuthoringRevisionConflict);
}
