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

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        CommercialCampaign campaign = null!;
        try
        {
            campaign = await RequireCampaignAsync(scope, tracked: true, token);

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
            var committed = await RequireCampaignAsync(scope, tracked: false, token);
            if (campaign.Status == CampaignStatuses.Confirmed && committed.ConfirmedRevision is { } committedRevision)
            {
                var existing = await CountRecipientsAsync(committed.CampaignId, committedRevision, token);
                return new ConfirmPromotionCampaignReceipt(committedRevision, committed.ParticipationDeadline!.Value, existing, true);
            }
            throw;
        }
        catch (DbUpdateConcurrencyException)
        {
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
        var now = clock.UtcNow;
        var rows = await db.CampaignParticipationRequests.AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId)
            .Select(x => new { x.Status, x.ResponseDeadline })
            .ToListAsync(token);
        int pending = 0, accepted = 0, declined = 0, expired = 0, superseded = 0;
        foreach (var row in rows)
        {
            switch (row.Status)
            {
                case CampaignParticipationStatuses.Accepted: accepted++; break;
                case CampaignParticipationStatuses.Declined: declined++; break;
                case CampaignParticipationStatuses.Superseded: superseded++; break;
                case CampaignParticipationStatuses.Pending:
                    if (now >= row.ResponseDeadline) expired++; else pending++;
                    break;
                default: expired++; break;
            }
        }
        return new CampaignParticipationSummary(campaign.CampaignId, campaign.Status, campaign.ConfirmedRevision,
            campaign.ParticipationDeadline, rows.Count, pending, accepted, declined, expired, superseded);
    }

    public async Task<SellerParticipationInboxPage> ListForSellerAsync(Guid sellerPartyId, string? statusFilter, int page,
        int pageSize, CancellationToken token)
    {
        if (sellerPartyId == Guid.Empty || page is < 1 or > 100000 || pageSize is < 1 or > MaxPageSize) Invalid();
        var now = clock.UtcNow;
        var status = (statusFilter ?? "").Trim().ToLowerInvariant();
        var query = db.CampaignParticipationRequests.AsNoTracking().Where(x => x.SellerPartyId == sellerPartyId);
        query = status switch
        {
            "" => query,
            CampaignParticipationStatuses.Pending => query.Where(x => x.Status == CampaignParticipationStatuses.Pending && x.ResponseDeadline > now),
            CampaignParticipationStatuses.Accepted => query.Where(x => x.Status == CampaignParticipationStatuses.Accepted),
            CampaignParticipationStatuses.Declined => query.Where(x => x.Status == CampaignParticipationStatuses.Declined),
            CampaignParticipationStatuses.Superseded => query.Where(x => x.Status == CampaignParticipationStatuses.Superseded),
            CampaignParticipationStatuses.Expired => query.Where(x =>
                (x.Status == CampaignParticipationStatuses.Pending && x.ResponseDeadline <= now)
                || x.Status == CampaignParticipationStatuses.Expired),
            _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation),
        };
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.RequestId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new SellerParticipationInboxPage(rows.Select(r => ToRow(r, now)).ToArray(), total, page, pageSize);
    }

    public async Task<SellerParticipationLetter> GetLetterAsync(Guid sellerPartyId, Guid requestId, CancellationToken token)
    {
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: false, token);
        return ToLetter(request, clock.UtcNow);
    }

    public async Task<SellerParticipationLetter> RespondAsync(Guid sellerPartyId, Guid requestId, bool accept, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        var now = clock.UtcNow;
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: true, token);
        if (accept) request.Accept(now); else request.Decline(now);
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();
        return ToLetter(request, now);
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

    private static SellerParticipationInboxRow ToRow(CampaignParticipationRequest r, DateTimeOffset now) =>
        new(r.RequestId, r.CampaignId, r.CampaignName, r.EffectiveFrom, r.EffectiveTo, r.ResponseDeadline,
            r.EffectiveStatus(now), Roles(r.Roles), r.CreatedAt, r.RespondedAt);

    private static SellerParticipationLetter ToLetter(CampaignParticipationRequest r, DateTimeOffset now) =>
        new(r.RequestId, r.CampaignId, r.CampaignName, r.EffectiveFrom, r.EffectiveTo, r.ResponseDeadline,
            r.EffectiveStatus(now), Roles(r.Roles), r.CreatedAt, r.RespondedAt, r.IsOpen(now));

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
