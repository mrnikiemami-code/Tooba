using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Owns the immutable authored scope copy; all writes join the contract confirmation transaction.</summary>
internal static class CampaignConsentScopeStore
{
    internal sealed record Metadata(IReadOnlyList<CampaignParticipationScopeGroup> Groups,
        CampaignParticipationConditionSummary Conditions);

    internal static async Task FreezeAsync(PromotionDbContext db, CampaignContractRevision revision,
        string scopeMaterial, IReadOnlyList<CampaignParticipationScopeGroup> groups,
        CampaignParticipationConditionSummary conditions, CancellationToken token)
    {
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null) throw Conflict();
        if (groups.Sum(g => g.Ids.Count) > 20
            || await db.Set<CampaignConsentScopeSnapshot>().AnyAsync(x => x.RevisionId == revision.RevisionId, token))
            throw Conflict();
        var references = groups.SelectMany(g => (g.Selections ?? []).Select(s => (g.Kind, Reference: s))).ToArray();
        if (references.Select(r => r.Reference.SelectionSetId).Distinct().Count() != references.Length)
            throw Conflict();
        var revisionId = revision.RevisionId;
        var header = CampaignConsentScopeSnapshot.Create(revisionId, revision.TermsFingerprint,
            scopeMaterial, JsonSerializer.Serialize(new Metadata(groups, conditions)));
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

    private static ContractOperationException Conflict() =>
        new(PromotionErrorCodes.AuthoringRevisionConflict);
}
