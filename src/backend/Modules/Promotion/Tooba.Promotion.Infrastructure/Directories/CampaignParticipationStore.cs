using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>
/// Owning-module store for campaign confirmation and the durable seller participation lifecycle.
/// Confirmation resolves the exact recipient set server-side, freezes it at one revision, and writes one
/// request per distinct seller inside the same transaction (never a browser-supplied list, never a send step).
/// </summary>
internal sealed class CampaignParticipationStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, IPromotionItemScopeResolver resolver) : ICampaignParticipationStore
{
    private const int MaxPageSize = 20;

    public async Task<ConfirmPromotionCampaignReceipt> ConfirmAsync(ConfirmPromotionCampaignRequest request, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        var scope = request.Scope;
        var now = clock.UtcNow;
        var fingerprint = request.TermsFingerprint?.Trim() ?? "";
        if (fingerprint.Length is 0 or > 128) Invalid();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var campaign = await RequireCampaignAsync(scope, tracked: true, token);
            if (campaign.SellerPartyId != scope.CallerSellerId || campaign.SellerPartyId.HasValue)
                throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);

            // The legacy endpoint accepts a client-authored ScopeSpec/fingerprint. It cannot issue
            // participation letters for an S11 contract revision. That workflow must derive both
            // from the immutable contract and owning server-side selection, not this request.
            if (await db.Set<CampaignContractRevision>().AsNoTracking()
                .AnyAsync(x => x.CampaignId == campaign.CampaignId, token))
                throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);

            // Idempotent replay: an exact re-confirm of the confirmed revision contacts no one again.
            if (campaign.IsConfirmationReplay(request.ExpectedRevision, request.ResponseDeadline, fingerprint))
            {
                var existing = await CountRecipientsAsync(campaign.CampaignId, campaign.ConfirmedRevision!.Value, token);
                await tx.CommitAsync(token);
                return new ConfirmPromotionCampaignReceipt(campaign.ConfirmedRevision.Value, campaign.ParticipationDeadline!.Value, existing, true);
            }

            campaign.Confirm(request.ExpectedRevision, request.ResponseDeadline, fingerprint, now);

            // Resolve the exact distinct eligible seller population from the authored scope. This is the
            // only authoritative recipient set; the response deadline and terms are frozen into every letter.
            var sellerIds = await resolver.ListAllEligibleSellerIdsAsync(campaign.SellerPartyId, request.Currency, request.ScopeSpec, token);
            if (sellerIds.Count == 0) throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
            var revision = campaign.ConfirmedRevision!.Value;
            var requests = new List<CampaignParticipationRequest>(sellerIds.Count);
            foreach (var sellerId in sellerIds.Distinct())
            {
                requests.Add(CampaignParticipationRequest.Create(ids.NewId(), campaign.CampaignId, revision, sellerId,
                    [PromotionParticipationRoles.Selling], request.ResponseDeadline, fingerprint,
                    campaign.Name, campaign.EffectiveFrom, campaign.EffectiveTo, now));
            }
            db.CampaignParticipationRequests.AddRange(requests);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new ConfirmPromotionCampaignReceipt(revision, request.ResponseDeadline, requests.Count, false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent identical confirm may have committed the recipient snapshot first. Re-read and
            // report the durable result as a replay rather than duplicating letters.
            db.ChangeTracker.Clear();
            await tx.RollbackAsync(token);
            await tx.DisposeAsync();
            var committed = await RequireCampaignAsync(scope, tracked: false, token);
            if (committed.IsConfirmationReplay(request.ExpectedRevision, request.ResponseDeadline, fingerprint)
                && committed.ConfirmedRevision is { } committedRevision)
            {
                var existing = await CountRecipientsAsync(committed.CampaignId, committedRevision, token);
                return new ConfirmPromotionCampaignReceipt(committedRevision, committed.ParticipationDeadline!.Value, existing, true);
            }
            throw;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            db.ChangeTracker.Clear();
            await tx.RollbackAsync(token);
            await tx.DisposeAsync();
            var committed = await RequireCampaignAsync(scope, tracked: false, token);
            if (committed.IsConfirmationReplay(request.ExpectedRevision, request.ResponseDeadline, fingerprint)
                && committed.ConfirmedRevision is { } committedRevision)
            {
                var existing = await CountRecipientsAsync(committed.CampaignId, committedRevision, token);
                return new ConfirmPromotionCampaignReceipt(committedRevision, request.ResponseDeadline, existing, true);
            }
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<CampaignParticipationSummary> GetSummaryAsync(PromotionCampaignScope scope, CancellationToken token)
    {
        var campaign = await RequireCampaignAsync(scope, tracked: false, token);
        if (campaign.SellerPartyId != scope.CallerSellerId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        var now = clock.UtcNow;
        var current = campaign.Status == CampaignStatuses.Confirmed && campaign.Revision == campaign.ConfirmedRevision
            ? campaign.ConfirmedRevision : null;
        var currentRows = db.CampaignParticipationRequests.AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId && current != null
                && x.CampaignRevision == current && x.TermsFingerprint == campaign.ParticipationFingerprint);
        var counts = await currentRows.GroupBy(row => row.Status == CampaignParticipationStatuses.Pending && row.ResponseDeadline <= now
                ? CampaignParticipationStatuses.Expired : row.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() }).ToListAsync(token);
        int Count(string status) => counts.FirstOrDefault(x => x.Status == status)?.Count ?? 0;
        var superseded = await db.CampaignParticipationRequests.AsNoTracking()
            .CountAsync(x => x.CampaignId == campaign.CampaignId && (current == null || x.CampaignRevision != current
                || x.TermsFingerprint != campaign.ParticipationFingerprint), token);
        return new CampaignParticipationSummary(campaign.CampaignId, campaign.Status, current,
            current != null ? campaign.ParticipationDeadline : null, counts.Sum(x => x.Count),
            Count(CampaignParticipationStatuses.Pending), Count(CampaignParticipationStatuses.Accepted),
            Count(CampaignParticipationStatuses.Declined), Count(CampaignParticipationStatuses.Expired),
            superseded + Count(CampaignParticipationStatuses.Superseded));
    }

    public async Task<SellerParticipationInboxPage> ListForSellerAsync(Guid sellerPartyId, string? statusFilter, int page,
        int pageSize, CancellationToken token)
    {
        if (sellerPartyId == Guid.Empty || page is < 1 or > 100000 || pageSize is < 1 or > MaxPageSize) Invalid();
        var now = clock.UtcNow;
        var status = (statusFilter ?? "").Trim().ToLowerInvariant();
        var query = from request in db.CampaignParticipationRequests.AsNoTracking()
                    join campaign in db.Set<CommercialCampaign>().AsNoTracking()
                        on request.CampaignId equals campaign.CampaignId
                    where request.SellerPartyId == sellerPartyId
                    let current = campaign.Status == CampaignStatuses.Confirmed
                        && campaign.Revision == request.CampaignRevision
                        && campaign.ConfirmedRevision == request.CampaignRevision
                        && campaign.ParticipationFingerprint == request.TermsFingerprint
                    select new { Request = request, Current = current };
        query = status switch
        {
            "" => query,
            CampaignParticipationStatuses.Pending => query.Where(x => x.Current && x.Request.Status == CampaignParticipationStatuses.Pending && x.Request.ResponseDeadline > now),
            CampaignParticipationStatuses.Accepted => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Accepted),
            CampaignParticipationStatuses.Declined => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Declined),
            CampaignParticipationStatuses.Superseded => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Superseded
                || (!x.Current && x.Request.Status == CampaignParticipationStatuses.Pending)),
            CampaignParticipationStatuses.Expired => query.Where(x =>
                (x.Current && x.Request.Status == CampaignParticipationStatuses.Pending && x.Request.ResponseDeadline <= now)
                || x.Request.Status == CampaignParticipationStatuses.Expired),
            _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation),
        };
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(x => x.Request.CreatedAt).ThenBy(x => x.Request.RequestId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new SellerParticipationInboxPage(rows.Select(r => ToRow(r.Request, now, r.Current)).ToArray(), total, page, pageSize);
    }

    public async Task<SellerParticipationLetter> GetLetterAsync(Guid sellerPartyId, Guid requestId, CancellationToken token)
    {
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: false, token);
        var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null), tracked: false, token);
        return ToLetter(request, clock.UtcNow, campaign.IsCurrentParticipation(request.CampaignRevision, request.TermsFingerprint));
    }

    public async Task<SellerParticipationLetter> RespondAsync(Guid sellerPartyId, Guid requestId, bool accept, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: true, token);
            var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null), tracked: false, token);
            var now = clock.UtcNow;
            if (!campaign.IsCurrentParticipation(request.CampaignRevision, request.TermsFingerprint))
                throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
            // The current persisted request has no immutable economic terms (benefits, eligible items,
            // or seller funding obligations). A seller may decline, but consent to unknown terms is invalid.
            if (accept) throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);
            request.Decline(now);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return ToLetter(request, now, true);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    private async Task<CommercialCampaign> RequireCampaignAsync(PromotionCampaignScope scope, bool tracked, CancellationToken token)
    {
        if (scope.CampaignId == Guid.Empty) Invalid();
        IQueryable<CommercialCampaign> query = db.Set<CommercialCampaign>();
        if (!tracked) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.CampaignId == scope.CampaignId
            && (scope.CallerSellerId == null || x.SellerPartyId == scope.CallerSellerId), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private async Task<CampaignParticipationRequest> RequireOwnedRequestAsync(Guid sellerPartyId, Guid requestId, bool tracked,
        CancellationToken token)
    {
        if (sellerPartyId == Guid.Empty || requestId == Guid.Empty) Invalid();
        IQueryable<CampaignParticipationRequest> query = db.CampaignParticipationRequests;
        if (!tracked) query = query.AsNoTracking();
        // Ownership is enforced in the predicate: a foreign letter id is not-found, never forbidden-leak.
        return await query.SingleOrDefaultAsync(x => x.RequestId == requestId && x.SellerPartyId == sellerPartyId, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.ParticipationRequestMissing);
    }

    private Task<int> CountRecipientsAsync(Guid campaignId, long revision, CancellationToken token) =>
        db.CampaignParticipationRequests.CountAsync(x => x.CampaignId == campaignId && x.CampaignRevision == revision, token);

    private static string[] Roles(string csv) =>
        string.IsNullOrWhiteSpace(csv) ? [] : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Status(CampaignParticipationRequest r, DateTimeOffset now, bool current) =>
        !current && r.Status == CampaignParticipationStatuses.Pending ? CampaignParticipationStatuses.Superseded : r.EffectiveStatus(now);

    private static SellerParticipationInboxRow ToRow(CampaignParticipationRequest r, DateTimeOffset now, bool current) =>
        new(r.RequestId, r.CampaignId, r.CampaignName, r.EffectiveFrom, r.EffectiveTo, r.ResponseDeadline,
            Status(r, now, current), Roles(r.Roles), r.CreatedAt, r.RespondedAt);

    private static SellerParticipationLetter ToLetter(CampaignParticipationRequest r, DateTimeOffset now, bool current) =>
        new(r.RequestId, r.CampaignId, r.CampaignName, r.EffectiveFrom, r.EffectiveTo, r.ResponseDeadline,
            Status(r, now, current), Roles(r.Roles), r.CreatedAt, r.RespondedAt, current && r.IsOpen(now), CanAccept: false);

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
