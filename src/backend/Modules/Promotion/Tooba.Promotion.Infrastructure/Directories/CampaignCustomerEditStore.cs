using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.Order.Contracts.Admin;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Internal campaign customer edit lifecycle and transactional staging.</summary>
internal sealed partial class CampaignCustomerEditStore : ICampaignCustomerEditStore
{
    private readonly PromotionDbContext db;
    private readonly IClock clock;
    private readonly IPromotionUseCaseGuard guard;
    private readonly IAdminCustomerSelectionSource customers;
    private readonly ICampaignCustomerMembershipAdmission membership;
    private readonly ICurrentEdition edition;
    private readonly ICurrentCommerceContext commerce;
    private readonly ICurrentStoreCommerceContext storeMarket;

    /// <summary>Shares the same scoped dependencies across lifecycle and matching operations.</summary>
    public CampaignCustomerEditStore(PromotionDbContext db, IClock clock, IPromotionUseCaseGuard guard,
        IAdminCustomerSelectionSource customers, ICampaignCustomerMembershipAdmission membership,
        ICurrentEdition edition, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeMarket)
    {
        this.db = db;
        this.clock = clock;
        this.guard = guard;
        this.customers = customers;
        this.membership = membership;
        this.edition = edition;
        this.commerce = commerce;
        this.storeMarket = storeMarket;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignCustomerEditSnapshot> BeginAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid requestId,
        string side, Guid criterionId, long expectedCampaignRevision, long expectedSetRevision, CancellationToken token, bool allowDraftCriterion = false)
    {
        Validate(scope, requestId);
        var fingerprint = CampaignCustomerSessionScopePolicy.Fingerprint(scope, grant);
        if (criterionId == Guid.Empty || expectedCampaignRevision < 1 || expectedSetRevision < 0
            || (side != CampaignCustomerSelectionSet.Include && side != CampaignCustomerSelectionSet.Exclude)) Invalid();
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        RequireCampaignScope(scope, grant, campaign);
        // Opportunistic cleanup of at most one expired edit, in the already locked campaign.
        await CleanupExpiredInLockedCampaignsAsync([campaign.CampaignId], clock.UtcNow, 1, token);
        var prior = await Sessions(scope).SingleOrDefaultAsync(x => x.SessionId == requestId, token);
        if (prior is not null)
        {
            prior.RequireDirectoryScope(fingerprint);
            if (prior.Side != side || prior.CriterionId != criterionId
                || prior.BaseCampaignRevision != expectedCampaignRevision || prior.BaseSetRevision != expectedSetRevision) Conflict();
            await tx.CommitAsync(token);
            return Snapshot(prior);
        }
        // A request ID is an idempotency key, never a bearer credential. Do not return another actor's receipt.
        if (await db.Set<CampaignCustomerEditSession>().AsNoTracking().AnyAsync(x => x.SessionId == requestId, token))
            Conflict();
        var set = await ReadSetAsync(campaign.CampaignId, side, criterionId, token);
        await RequireDirectCriterionAsync(campaign.CampaignId, side, criterionId, token,
            allowDraftCriterion && campaign.Status == CampaignStatuses.Draft && set is null);
        if (campaign.Revision != expectedCampaignRevision || (set?.Revision ?? 0) != expectedSetRevision) Conflict();
        var session = CampaignCustomerEditSession.Create(requestId, scope.ActorUserId, campaign, side, criterionId, set, clock.UtcNow);
        session.BindDirectoryScope(fingerprint);
        if (IsRestricted(grant)) await RequireWholeEffectiveSelectionAdmittedAsync(session, grant, token);
        db.Add(session);
        try
        {
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return Snapshot(session);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Covers races on a request ID across different campaign locks.
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally { db.Entry(session).State = EntityState.Detached; }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignCustomerEditSnapshot> GetAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId, CancellationToken token)
    {
        Validate(scope, sessionId);
        var campaign = await RequireCampaignAsync(scope, false, token);
        RequireCampaignScope(scope, grant, campaign);
        return Snapshot(await RequireBoundSessionAsync(scope, grant, sessionId, token));
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignCustomerEditSnapshot> ConfirmAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId,
        long expectedRevision, CancellationToken token)
    {
        Validate(scope, sessionId);
        if (expectedRevision < 1) Invalid();
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        RequireCampaignScope(scope, grant, campaign);
        var session = await RequireBoundSessionAsync(scope, grant, sessionId, token);
        if (session.IsReplay("confirmed", expectedRevision))
        {
            await tx.CommitAsync(token);
            return Snapshot(session);
        }
        if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedRevision) Conflict();
        var set = await ReadSetAsync(campaign.CampaignId, session.Side, session.CriterionId, token);
        session.RequireBase(campaign, set);
        await RequireDirectCriterionAsync(campaign.CampaignId, session.Side, session.CriterionId, token);
        if (IsRestricted(grant))
        {
            await RequireWholeEffectiveSelectionAdmittedAsync(session, grant, token);
            await RequireRemovedMembersAdmittedAsync(session, grant, token);
        }
        var added = await db.Set<CampaignCustomerEditMember>().CountAsync(x => x.SessionId == sessionId && x.IsSelected, token);
        var removed = await db.Set<CampaignCustomerEditMember>().CountAsync(x => x.SessionId == sessionId && !x.IsSelected, token);
        var now = clock.UtcNow;
        session.Confirm(expectedRevision, campaign, set, added, removed, now);
        var isNew = set is null;
        set ??= CampaignCustomerSelectionSet.Create(session.SelectionSetId, campaign, session.Side, session.CriterionId, now);
        var setRevision = set.Revision;
        db.Attach(campaign);
        db.Attach(session);
        // Session was mutated while detached; explicitly retain original concurrency revision.
        db.Entry(session).Property(x => x.Revision).OriginalValue = expectedRevision;
        db.Entry(session).Property(x => x.Revision).IsModified = true;
        db.Entry(session).Property(x => x.State).IsModified = true;
        db.Entry(session).Property(x => x.ClosedAt).IsModified = true;
        if (isNew) db.Add(set); else db.Attach(set);
        try
        {
            campaign.AdvanceRevision(session.BaseCampaignRevision, now);
            set.ApplyCommittedDelta(setRevision, added, removed);
            await db.SaveChangesAsync(token);
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.campaign_customer_selection_members(selection_set_id, customer_user_id)
                SELECT {set.SelectionSetId}, customer_user_id
                FROM promotion.campaign_customer_edit_members
                WHERE session_id = {sessionId} AND is_selected = TRUE
                ON CONFLICT (selection_set_id, customer_user_id) DO NOTHING
                """, token);
            var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM promotion.campaign_customer_selection_members m
                USING promotion.campaign_customer_edit_members d
                WHERE d.session_id = {sessionId} AND d.is_selected = FALSE
                  AND m.selection_set_id = {set.SelectionSetId} AND m.customer_user_id = d.customer_user_id
                """, token);
            if (inserted != added || deleted != removed) Conflict();
            await db.Set<CampaignCustomerEditMember>().Where(x => x.SessionId == sessionId).ExecuteDeleteAsync(token);
            await tx.CommitAsync(token);
            return Snapshot(session);
        }
        catch (DbUpdateConcurrencyException) { throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict); }
        finally
        {
            db.Entry(campaign).State = EntityState.Detached;
            db.Entry(session).State = EntityState.Detached;
            db.Entry(set).State = EntityState.Detached;
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignCustomerEditSnapshot> CancelAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, Guid sessionId,
        long expectedRevision, CancellationToken token)
    {
        Validate(scope, sessionId);
        if (expectedRevision < 1) Invalid();
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        RequireCampaignScope(scope, grant, campaign);
        var session = await RequireBoundSessionAsync(scope, grant, sessionId, token);
        if (session.IsReplay("cancelled", expectedRevision))
        {
            await tx.CommitAsync(token);
            return Snapshot(session);
        }
        db.Attach(session);
        try
        {
            session.Cancel(expectedRevision, clock.UtcNow);
            await db.Set<CampaignCustomerEditMember>().Where(x => x.SessionId == sessionId).ExecuteDeleteAsync(token);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return Snapshot(session);
        }
        catch (DbUpdateConcurrencyException) { throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict); }
        finally { db.Entry(session).State = EntityState.Detached; }
    }

    private IQueryable<CampaignCustomerEditSession> Sessions(CampaignCustomerEditScope scope) =>
        db.Set<CampaignCustomerEditSession>().AsNoTracking()
            .Where(x => x.CampaignId == scope.Campaign.CampaignId && x.ActorUserId == scope.ActorUserId);

    private async Task<CampaignCustomerEditSession> RequireSessionAsync(CampaignCustomerEditScope scope, Guid id, CancellationToken token) =>
        await Sessions(scope).SingleOrDefaultAsync(x => x.SessionId == id, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);

    private async Task<CampaignCustomerEditSession> RequireBoundSessionAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid id, CancellationToken token)
    {
        var fingerprint = CampaignCustomerSessionScopePolicy.Fingerprint(scope, grant);
        var session = await RequireSessionAsync(scope, id, token);
        session.RequireDirectoryScope(fingerprint);
        return session;
    }

    private static bool IsRestricted(CampaignCustomerDirectoryGrant grant) => grant.SellerPartyId is not null || grant.Market is not null;

    private Task<CampaignCustomerSelectionSet?> ReadSetAsync(Guid campaignId, string side, Guid criterionId, CancellationToken token) =>
        db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId && x.Side == side && x.CriterionId == criterionId, token);

    private void RequireCampaignScope(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant, CommercialCampaign campaign)
    {
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
        // A platform grant is intentionally owner-wide for legacy unpinned campaigns.
        // Once typed targeting binds a campaign to a market, all tree/session operations
        // must execute under the same trusted effective market.
        if (campaign.Market is not null
            && (campaign.Market != (grant.Market ?? storeMarket.Current?.Market)
                || (storeMarket.Current?.Market is { } current && current != campaign.Market)))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }

    private async Task<CommercialCampaign> RequireCampaignAsync(CampaignCustomerEditScope scope, bool lockRow, CancellationToken token)
    {
        var campaignId = scope.Campaign.CampaignId;
        var seller = scope.Campaign.EffectiveOwnerSellerId;
        var query = db.Set<CommercialCampaign>().AsNoTracking();
        if (lockRow)
        {
            // Serialize all writes per campaign, including simultaneous begin/confirm/cancel.
            // The campaign revision is also a concurrency token for existing campaign writers.
            var locked = await db.Database.SqlQuery<Guid>($"""
                SELECT campaign_id AS "Value" FROM promotion.commercial_campaigns
                WHERE campaign_id = {campaignId}
                  AND (CAST({seller} AS uuid) IS NULL OR seller_party_id = {seller})
                FOR UPDATE
                """).ToArrayAsync(token);
            if (locked.Length != 1) throw new ContractOperationException(PromotionErrorCodes.Missing);
        }
        return await query.SingleOrDefaultAsync(x => x.CampaignId == campaignId
            && (seller == null || x.SellerPartyId == seller), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private CampaignCustomerEditSnapshot Snapshot(CampaignCustomerEditSession x) =>
        new(x.SessionId, x.SelectionSetId, x.CriterionId, x.Side, x.BaseCampaignRevision, x.BaseSetRevision,
            x.Revision, x.MemberCount, x.State == "editing" && !x.IsActiveAt(clock.UtcNow) ? "expired" : x.State,
            x.ExpiresAt, x.State == "confirmed" ? x.BaseCampaignRevision + 1 : null,
            x.State == "confirmed" ? (x.BaseSetRevision == 0 ? 2 : x.BaseSetRevision + 1) : null);

    private void EnsureClean()
    {
        if (db.ChangeTracker.HasChanges()) Invalid();
    }

    private static void Validate(CampaignCustomerEditScope scope, Guid id)
    {
        if (scope is null || scope.Campaign is null || scope.Campaign.CampaignId == Guid.Empty
            || scope.Campaign.CallerSellerId == Guid.Empty || scope.Campaign.OwnerSellerId == Guid.Empty
            || scope.ActorUserId == Guid.Empty || id == Guid.Empty) Invalid();
    }
    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    private static void Conflict() => throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
}
