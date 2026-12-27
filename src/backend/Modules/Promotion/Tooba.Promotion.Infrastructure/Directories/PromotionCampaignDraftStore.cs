using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Party.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Campaign and child rule identity authoring; all writes remain inside Promotion.</summary>
internal sealed class PromotionCampaignDraftStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, ISellerReferenceLookup sellers) : IPromotionCampaignDraftStore
{
/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionCampaignDraft> CreateAsync(Guid? authorizedOwnerSellerId, string name,
        DateTimeOffset from, DateTimeOffset? to, CancellationToken token, Guid? creationId = null)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (authorizedOwnerSellerId is Guid owner)
        {
            var admitted = await sellers.ResolveAsync([owner], token);
            if (admitted.IsFailure) throw new SemanticException(admitted.FirstError);
            if (admitted.Value.Count != 1 || admitted.Value[0] != owner)
                throw new ContractOperationException(PromotionErrorCodes.Missing);
        }
        if (creationId == Guid.Empty) Invalid();
        // PostgreSQL stores microseconds; compare the same canonical precision on retry.
        from = CanonicalCreationInstant(from);
        to = to is { } end ? CanonicalCreationInstant(end) : null;
        if (to <= from) Invalid();

        if (creationId is Guid requested)
        {
            var existing = await FindCreationAsync(requested, token);
            if (existing is not null)
                return ReplayCreation(existing, authorizedOwnerSellerId, name, from, to);
        }

        var campaign = CommercialCampaign.CreateDraft(creationId ?? ids.NewId(), authorizedOwnerSellerId, name, from, to, clock.UtcNow);
        db.Set<CommercialCampaign>().Add(campaign);
        try
        {
            await db.SaveChangesAsync(token);
            return ToView(campaign);
        }
        catch (DbUpdateException ex) when (creationId.HasValue
            && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another request with the same creation identity may have committed first.
            // Never convert an unrelated constraint failure into a successful response.
            db.Entry(campaign).State = EntityState.Detached;
            var existing = await FindCreationAsync(creationId.Value, token);
            if (existing is null) throw;
            return ReplayCreation(existing, authorizedOwnerSellerId, name, from, to);
        }
        finally { db.Entry(campaign).State = EntityState.Detached; }
    }

    private Task<CommercialCampaign?> FindCreationAsync(Guid id, CancellationToken token) =>
        db.Set<CommercialCampaign>().AsNoTracking().SingleOrDefaultAsync(x => x.CampaignId == id, token);

    private static PromotionCampaignDraft ReplayCreation(CommercialCampaign campaign, Guid? owner, string name,
        DateTimeOffset from, DateTimeOffset? to)
    {
        campaign.RequireCreationReplay(owner, name, from, to);
        return ToView(campaign);
    }

    private static DateTimeOffset CanonicalCreationInstant(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionCampaignDraft> GetAsync(PromotionCampaignScope scope, CancellationToken token) =>
        ToView(await RequireCampaignAsync(scope, false, token));

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionCampaignRuleReceipt> AppendRuleAsync(PromotionCampaignScope scope, string name,
        long expectedRevision, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        foreach (var entry in db.ChangeTracker.Entries<CommercialCampaign>()
                     .Where(x => x.Entity.CampaignId == scope.CampaignId).ToArray())
            entry.State = EntityState.Detached;

        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.ReadCommitted, token);
        CommercialCampaign? campaign = null;
        PromotionDefinition? rule = null;
        PromotionVersion? version = null;
        PromotionConditionNode? root = null;
        try
        {
            campaign = await RequireCampaignAsync(scope, true, token);
            var now = clock.UtcNow;
            campaign.AdvanceRevision(expectedRevision, now);
            // Serialize changes to the campaign's rule collection before inserting any child.
            await db.SaveChangesAsync(token);
            rule = campaign.CreateRuleDraft(ids.NewId(), name, now);
            version = PromotionVersion.CreateDraft(ids.NewId(), rule.PromotionId, 1, now);
            root = PromotionConditionNode.CreateGroup(ids.NewId(), version.PromotionVersionId, null, 0, "all", now);
            db.Promotions.Add(rule);
            db.Set<PromotionVersion>().Add(version);
            db.Set<PromotionConditionNode>().Add(root);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new(new(rule.PromotionId, version.PromotionVersionId, root.NodeId, version.VersionNumber,
                version.Revision, rule.Name, rule.SellerPartyId, rule.EffectiveFrom, rule.EffectiveTo, rule.CampaignId),
                campaign.Revision);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            if (root is not null) db.Entry(root).State = EntityState.Detached;
            if (version is not null) db.Entry(version).State = EntityState.Detached;
            if (rule is not null) db.Entry(rule).State = EntityState.Detached;
            if (campaign is not null) db.Entry(campaign).State = EntityState.Detached;
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionCampaignRulePage> ReadRulesAsync(PromotionCampaignScope scope, int page,
        int pageSize, CancellationToken token)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        var baseQuery = from rule in db.Promotions.AsNoTracking()
                        join version in db.Set<PromotionVersion>().AsNoTracking()
                            on rule.PromotionId equals version.PromotionId
                        join root in db.Set<PromotionConditionNode>().AsNoTracking()
                            on version.PromotionVersionId equals root.PromotionVersionId
                        where rule.CampaignId == campaign.CampaignId && rule.RuleSchemaVersion == 1
                            && rule.SellerPartyId == campaign.SellerPartyId
                            && version.State == "draft" && root.ParentNodeId == null
                        select new PromotionAuthoringDraft(rule.PromotionId, version.PromotionVersionId,
                            root.NodeId, version.VersionNumber, version.Revision, rule.Name, rule.SellerPartyId,
                            rule.EffectiveFrom, rule.EffectiveTo, rule.CampaignId);
        var total = await baseQuery.CountAsync(token);
        var rows = await (from rule in db.Promotions.AsNoTracking()
                          join version in db.Set<PromotionVersion>().AsNoTracking()
                              on rule.PromotionId equals version.PromotionId
                          join root in db.Set<PromotionConditionNode>().AsNoTracking()
                              on version.PromotionVersionId equals root.PromotionVersionId
                          where rule.CampaignId == campaign.CampaignId && rule.RuleSchemaVersion == 1
                              && rule.SellerPartyId == campaign.SellerPartyId
                              && version.State == "draft" && root.ParentNodeId == null
                          orderby rule.PromotionId
                          select new PromotionAuthoringDraft(rule.PromotionId, version.PromotionVersionId,
                              root.NodeId, version.VersionNumber, version.Revision, rule.Name, rule.SellerPartyId,
                              rule.EffectiveFrom, rule.EffectiveTo, rule.CampaignId))
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new(rows, total, campaign.Revision);
    }

    public Task<PromotionCampaignDraftPage> ListAsync(Guid? authorizedOwnerSellerId, int page, int pageSize, CancellationToken token)
    {
        if (authorizedOwnerSellerId == Guid.Empty || page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        return ListPageAsync(db.Set<CommercialCampaign>().AsNoTracking()
            .Where(x => x.SellerPartyId == authorizedOwnerSellerId), page, pageSize, token);
    }

    public Task<PromotionCampaignDraftPage> ListSellerOwnedAsync(int page, int pageSize, CancellationToken token)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        return ListPageAsync(db.Set<CommercialCampaign>().AsNoTracking()
            .Where(x => x.SellerPartyId != null), page, pageSize, token);
    }

    private async Task<PromotionCampaignDraftPage> ListPageAsync(IQueryable<CommercialCampaign> query, int page,
        int pageSize, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.CampaignId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new PromotionCampaignDraft(x.CampaignId, x.SellerPartyId, x.Name, x.EffectiveFrom, x.EffectiveTo, x.Revision, null))
            .ToArrayAsync(token);
        // Page identities are authorized before querying revision metadata. The two bounded
        // set queries avoid loading whole contracts or condition members for list rows.
        var campaignIds = rows.Select(x => x.CampaignId).ToArray();
        var revisionQuery = db.Set<CampaignContractRevision>().AsNoTracking();
        var revisions = await revisionQuery.Where(x => campaignIds.Contains(x.CampaignId)
                && !revisionQuery.Any(y => y.CampaignId == x.CampaignId && y.RevisionNumber > x.RevisionNumber))
            .Select(x => new { x.CampaignId, x.RevisionId, x.SellerPartyId, x.Lifecycle, x.Name,
                x.LocalizedNamesJson, x.EffectiveFrom, x.EffectiveTo }).ToArrayAsync(token);
        var revisionIds = revisions.Select(x => x.RevisionId).ToArray();
        var limits = await db.Set<CampaignLimits>().AsNoTracking().Where(x => revisionIds.Contains(x.RevisionId))
            .Select(x => new { x.RevisionId, x.BudgetMode, x.BudgetCapMinor }).ToDictionaryAsync(x => x.RevisionId, token);
        var latest = revisions.ToDictionary(x => x.CampaignId);
        var summaries = rows.Select(row =>
        {
            if (!latest.TryGetValue(row.CampaignId, out var revision))
                return row with { Summary = new("draft", row.Name, null, row.EffectiveFrom, row.EffectiveTo, null, null) };
            if (revision.SellerPartyId != row.SellerPartyId) Invalid();
            limits.TryGetValue(revision.RevisionId, out var limit);
            var names = ReadListNames(revision.LocalizedNamesJson);
            return row with { Summary = new(revision.Lifecycle, revision.Name, names, revision.EffectiveFrom,
                revision.EffectiveTo, limit?.BudgetMode, limit?.BudgetCapMinor) };
        }).ToArray();
        await tx.CommitAsync(token);
        return new(summaries, total, page, pageSize);
    }

    internal static IReadOnlyDictionary<string, string>? ReadListNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private async Task<CommercialCampaign> RequireCampaignAsync(PromotionCampaignScope scope, bool tracked,
        CancellationToken token)
    {
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty) Invalid();
        var ownerSellerId = scope.EffectiveOwnerSellerId;
        IQueryable<CommercialCampaign> query = db.Set<CommercialCampaign>();
        if (!tracked) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.CampaignId == scope.CampaignId
            && (ownerSellerId == null || x.SellerPartyId == ownerSellerId), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private static PromotionCampaignDraft ToView(CommercialCampaign c) =>
        new(c.CampaignId, c.SellerPartyId, c.Name, c.EffectiveFrom, c.EffectiveTo, c.Revision);

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
