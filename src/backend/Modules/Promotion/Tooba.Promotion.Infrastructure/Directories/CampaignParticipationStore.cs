using System.Data;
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

/// <summary>
/// Owning-module store for campaign confirmation and the durable seller participation lifecycle.
/// Confirmation resolves the exact recipient set server-side, freezes it at one revision, and writes one
/// request per distinct seller inside the same transaction (never a browser-supplied list, never a send step).
/// </summary>
internal sealed partial class CampaignParticipationStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, IPromotionItemScopeResolver resolver,
    ICampaignContractStore contracts) : ICampaignParticipationStore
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

            // A legacy confirmation has no persisted benefits to freeze; historical confirmed
            // revisions remain readable and replayable above, but new confirmations are rejected.
            var revisionIds = db.Set<CampaignContractRevision>().AsNoTracking()
                .Where(x => x.CampaignId == campaign.CampaignId)
                .Select(x => x.RevisionId);
            var hasBenefits = await db.Set<CampaignBenefit>().AsNoTracking()
                .AnyAsync(x => revisionIds.Contains(x.RevisionId), token);
            if (!hasBenefits)
                throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);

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
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, tracked: false, token);
        if (campaign.SellerPartyId != scope.EffectiveOwnerSellerId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        var now = clock.UtcNow;
        var current = await ResolveCurrentRevisionAsync(campaign, token);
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
        var pendingReplacements = 0;
        var approvedReplacements = 0;
        if (current is { } currentRevision)
        {
            var openRequestIds = await currentRows
                .Where(x => x.Status == CampaignParticipationStatuses.Pending && x.ResponseDeadline > now)
                .Select(x => x.RequestId).ToArrayAsync(token);
            if (openRequestIds.Length > 0)
            {
                pendingReplacements = await db.Set<CampaignGiftReplacementProposal>().AsNoTracking()
                    .CountAsync(x => x.RequestId != Guid.Empty && openRequestIds.Contains(x.RequestId)
                        && x.Status == GiftReplacementProposalStatuses.Pending, token);
            }
            approvedReplacements = await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
                .CountAsync(x => x.CampaignId == campaign.CampaignId && x.CampaignRevision == currentRevision, token);
        }
        await tx.CommitAsync(token);
        return new CampaignParticipationSummary(campaign.CampaignId, campaign.Status, current,
            current != null ? campaign.ParticipationDeadline : null, counts.Sum(x => x.Count),
            Count(CampaignParticipationStatuses.Pending), Count(CampaignParticipationStatuses.Accepted),
            Count(CampaignParticipationStatuses.Declined), Count(CampaignParticipationStatuses.Expired),
            superseded + Count(CampaignParticipationStatuses.Superseded),
            Count(CampaignParticipationStatuses.Excluded), pendingReplacements, approvedReplacements);
    }

    public async Task<CampaignParticipationRosterPage> GetRosterAsync(PromotionCampaignScope scope, long revision,
        int page, IReadOnlyCollection<Guid>? matchingSellerIds, CancellationToken token)
    {
        if (revision < 1 || page is < 1 or > 100000 || matchingSellerIds is { Count: >= 2000 }
            || matchingSellerIds?.Contains(Guid.Empty) == true) Invalid();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, tracked: false, token);
        if (campaign.SellerPartyId != scope.EffectiveOwnerSellerId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (await ResolveCurrentRevisionAsync(campaign, token) != revision
            || string.IsNullOrWhiteSpace(campaign.ParticipationFingerprint))
            throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);

        var now = clock.UtcNow;
        var rows = db.CampaignParticipationRequests.AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId && x.CampaignRevision == revision
                && x.TermsFingerprint == campaign.ParticipationFingerprint);
        if (matchingSellerIds is not null)
        {
            var allowed = matchingSellerIds.Distinct().ToArray();
            // Empty search result means no matching recipients, never an unrestricted query.
            if (allowed.Length == 0)
            {
                await tx.CommitAsync(token);
                return new CampaignParticipationRosterPage(campaign.CampaignId, revision, page, MaxPageSize, 0, []);
            }
            rows = rows.Where(x => allowed.Contains(x.SellerPartyId));
        }
        var total = await rows.CountAsync(token);
        var selected = await rows.OrderBy(x => x.SellerPartyId)
            .Skip((page - 1) * MaxPageSize).Take(MaxPageSize).ToArrayAsync(token);
        var revisionFlag = await db.Set<CampaignContractRevision>().AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId && x.RevisionNumber == revision)
            .Select(x => (bool?)x.AllowSellerGiftReplacement).SingleOrDefaultAsync(token) ?? false;
        var requestIds = selected.Select(x => x.RequestId).ToArray();
        var proposalsByRequest = new Dictionary<Guid, CampaignGiftReplacementProposal[]>();
        var agreementsByRequest = new Dictionary<Guid, CampaignGiftReplacementAgreement>();
        if (requestIds.Length > 0)
        {
            foreach (var group in (await db.Set<CampaignGiftReplacementProposal>().AsNoTracking()
                .Where(x => requestIds.Contains(x.RequestId)).OrderByDescending(x => x.ProposalVersion)
                .ToArrayAsync(token)).GroupBy(x => x.RequestId))
                proposalsByRequest[group.Key] = group.ToArray();
            foreach (var group in (await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
                .Where(x => requestIds.Contains(x.RequestId)).ToArrayAsync(token)).GroupBy(x => x.RequestId))
                agreementsByRequest[group.Key] = group.OrderBy(x => x.ApprovedAt).Last();
        }
        var result = selected.Select(x =>
        {
            var history = (proposalsByRequest.TryGetValue(x.RequestId, out var own) ? own : [])
                .Select(p => ToProposalView(p, x.Status, current: true, now)).ToArray();
            var pending = history.FirstOrDefault(v => v.Status == GiftReplacementProposalStatuses.Pending);
            return new CampaignParticipationRosterRow(x.SellerPartyId, null, Roles(x.Roles),
                x.EffectiveStatus(now), x.Status == CampaignParticipationStatuses.Accepted
                || (x.Status == CampaignParticipationStatuses.Pending && now < x.ResponseDeadline),
                revisionFlag, pending, history,
                agreementsByRequest.TryGetValue(x.RequestId, out var agreement)
                    ? ToAgreementView(agreement) : null, x.RequestId);
        }).ToArray();
        await tx.CommitAsync(token);
        return new CampaignParticipationRosterPage(campaign.CampaignId, revision, page, MaxPageSize, total, result);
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
                    let contractLifecycle = db.Set<CampaignContractRevision>().AsNoTracking()
                        .Where(contract => contract.CampaignId == request.CampaignId
                            && contract.RevisionNumber == request.CampaignRevision)
                        .Select(contract => contract.Lifecycle)
                        .FirstOrDefault()
                    let current = campaign.Status == CampaignStatuses.Confirmed
                        && campaign.ConfirmedRevision == request.CampaignRevision
                        && campaign.ParticipationFingerprint == request.TermsFingerprint
                        && (contractLifecycle == null
                            ? campaign.Revision == request.CampaignRevision
                            : contractLifecycle == CampaignContractLifecycles.Confirmed
                                || contractLifecycle == CampaignContractLifecycles.Published
                                || contractLifecycle == CampaignContractLifecycles.Active)
                    select new { Request = request, Current = current };
        query = status switch
        {
            "" => query,
            CampaignParticipationStatuses.Pending => query.Where(x => x.Current && x.Request.Status == CampaignParticipationStatuses.Pending && x.Request.ResponseDeadline > now),
            CampaignParticipationStatuses.Accepted => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Accepted),
            CampaignParticipationStatuses.Declined => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Declined),
            CampaignParticipationStatuses.Excluded => query.Where(x => x.Request.Status == CampaignParticipationStatuses.Excluded),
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
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: false, token);
        var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null), tracked: false, token);
        var now = clock.UtcNow;
        var current = await IsCurrentAsync(campaign, request.CampaignRevision, request.TermsFingerprint, token);
        var letter = await ToLetterAsync(request, current, now, token);
        await tx.CommitAsync(token);
        return letter;
    }

    public async Task<SellerParticipationScopePage> ReadScopePageAsync(Guid sellerPartyId, Guid requestId,
        Guid revisionId, string termsFingerprint, string kind, Guid selectionSetId, long setRevision,
        int memberCount, int page, CancellationToken token)
    {
        if (revisionId == Guid.Empty || selectionSetId == Guid.Empty || setRevision < 1
            || memberCount is < 1 or > PromotionConditionSelectionSet.MaximumStaticMembers
            || page is < 1 or > 25000 || string.IsNullOrWhiteSpace(termsFingerprint) || string.IsNullOrWhiteSpace(kind))
            Invalid();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: false, token);
        // No arbitrary selection access: only the exact revision and fingerprint on this seller's
        // durable request. Stale historical scope is unavailable instead of using newer members.
        var terms = await TryGetTermsAsync(request.CampaignId, request.CampaignRevision, token);
        if (terms is null || terms.RevisionId != revisionId
            || !string.Equals(terms.TermsFingerprint, request.TermsFingerprint, StringComparison.Ordinal)
            || !string.Equals(terms.TermsFingerprint, termsFingerprint, StringComparison.Ordinal)
            || terms.ParticipationDeadline != request.ResponseDeadline)
            throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);
        var reference = terms.ItemScope.Where(x => x.Kind == kind)
            .SelectMany(x => x.Selections ?? Array.Empty<CampaignParticipationScopeReference>())
            .SingleOrDefault(x => x.SelectionSetId == selectionSetId);
        if (reference is null || reference.SetRevision != setRevision || reference.MemberCount != memberCount)
            throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);
        var frozen = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking()
            .AnyAsync(x => x.RevisionId == revisionId, token);
        var members = frozen
            ? db.Set<CampaignConsentScopeMember>().AsNoTracking()
                .Where(x => x.RevisionId == revisionId && x.SelectionSetId == selectionSetId).Select(x => x.ReferenceId)
            : db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => x.SelectionSetId == selectionSetId).Select(x => x.ReferenceId);
        var rows = await members.OrderBy(x => x).Skip((page - 1) * MaxPageSize).Take(MaxPageSize).ToArrayAsync(token);
        var expected = Math.Max(0, Math.Min(MaxPageSize, memberCount - (page - 1) * MaxPageSize));
        if (rows.Length != expected || rows.Contains(Guid.Empty))
            throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);
        // Current seller relevance is additive to the exact immutable authored page. An owner
        // directory failure is not a false empty match and cannot change consent/fingerprint.
        IReadOnlyList<Guid>? sellerRelevant = null;
        try
        {
            var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null), tracked: false, token);
            if (await IsCurrentAsync(campaign, request.CampaignRevision, request.TermsFingerprint, token))
                sellerRelevant = await resolver.ReadSellerRelevantScopeMembersAsync(sellerPartyId, terms.Market,
                    terms.Currency, kind, rows, token);
            if (sellerRelevant is not null && (sellerRelevant.Distinct().Count() != sellerRelevant.Count
                || sellerRelevant.Any(id => !rows.Contains(id))))
                sellerRelevant = null;
        }
        catch (ContractOperationException)
        {
            sellerRelevant = null;
        }
        await tx.CommitAsync(token);
        return new SellerParticipationScopePage(revisionId, termsFingerprint, kind, selectionSetId, setRevision,
            memberCount, page, MaxPageSize, rows, sellerRelevant);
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
            if (!await IsCurrentAsync(campaign, request.CampaignRevision, request.TermsFingerprint, token))
                throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
            // Acceptance requires the independently reread immutable contract terms: matching
            // fingerprint, deadline and an active lifecycle. Declining an open letter stays allowed.
            if (accept)
            {
                if (!request.IsOpen(now))
                    throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
                var terms = await TryGetTermsAsync(request.CampaignId, request.CampaignRevision, token);
                if (terms is null || !IsActiveLifecycle(terms.Lifecycle)
                    || !string.Equals(terms.TermsFingerprint, request.TermsFingerprint, StringComparison.Ordinal)
                    || terms.ParticipationDeadline != request.ResponseDeadline)
                    throw new ContractOperationException(PromotionErrorCodes.ParticipationTermsUnavailable);
                // A pending replacement proposal blocks competing acceptance of the original terms;
                // the seller must withdraw it or wait for the owner's decision first.
                var pendingProposal = await db.Set<CampaignGiftReplacementProposal>()
                    .AnyAsync(x => x.RequestId == request.RequestId
                        && x.Status == GiftReplacementProposalStatuses.Pending, token);
                if (pendingProposal)
                    throw new ContractOperationException(PromotionErrorCodes.GiftReplacementRejected);
                request.Accept(now);
            }
            else
            {
                request.Decline(now);
                // Declining the participation always remains allowed and invalidates any pending
                // replacement proposal in the same transaction.
                await InvalidateRequestProposalsAsync(request.RequestId, now, token);
            }
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return await ToLetterAsync(request, true, now, token);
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

    public async Task<SellerParticipationExclusionReceipt> ExcludeAsync(PromotionCampaignScope scope,
        long campaignRevision, Guid sellerPartyId, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty || campaignRevision < 1 || sellerPartyId == Guid.Empty) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var campaign = await RequireCampaignAsync(scope, tracked: true, token);
            // Platform scope is exact ownership, not the wildcard used for internal lookups.
            if (campaign.SellerPartyId != scope.EffectiveOwnerSellerId)
                throw new ContractOperationException(PromotionErrorCodes.Missing);
            var request = await db.CampaignParticipationRequests
                .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId
                    && x.CampaignRevision == campaignRevision && x.SellerPartyId == sellerPartyId, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.ParticipationRequestMissing);
            var now = clock.UtcNow;
            if (!await IsCurrentAsync(campaign, request.CampaignRevision, request.TermsFingerprint, token))
                throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
            if (request.Status == CampaignParticipationStatuses.Pending && now >= request.ResponseDeadline)
                throw new ContractOperationException(PromotionErrorCodes.ParticipationResponseRejected);
            request.Exclude(now);
            await InvalidateRequestProposalsAsync(request.RequestId, now, token);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new SellerParticipationExclusionReceipt(campaign.CampaignId, request.CampaignRevision,
                sellerPartyId, request.Status);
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

    private async Task<long?> ResolveCurrentRevisionAsync(CommercialCampaign campaign, CancellationToken token)
    {
        if (campaign.Status != CampaignStatuses.Confirmed || campaign.ConfirmedRevision is not { } confirmed
            || campaign.ParticipationFingerprint is null)
            return null;
        var contract = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId && x.RevisionNumber == confirmed, token);
        if (contract is null)
            return campaign.Revision == confirmed ? confirmed : null;
        if (!IsActiveLifecycle(contract.Lifecycle)) return null;
        var terms = await TryGetTermsAsync(campaign.CampaignId, confirmed, token, requireCurrentScope: true);
        return terms is not null
            && string.Equals(terms.TermsFingerprint, campaign.ParticipationFingerprint, StringComparison.Ordinal)
            && terms.ParticipationDeadline == campaign.ParticipationDeadline
            ? confirmed : null;
    }

    private async Task<bool> IsCurrentAsync(CommercialCampaign campaign, long revision, string fingerprint,
        CancellationToken token)
    {
        if (campaign.Status != CampaignStatuses.Confirmed || campaign.ConfirmedRevision != revision
            || !string.Equals(campaign.ParticipationFingerprint, fingerprint, StringComparison.Ordinal))
            return false;
        var contract = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId && x.RevisionNumber == revision, token);
        if (contract is null) return campaign.Revision == revision;
        if (!IsActiveLifecycle(contract.Lifecycle)) return false;
        var terms = await TryGetTermsAsync(campaign.CampaignId, revision, token, requireCurrentScope: true);
        return terms is not null && IsActiveLifecycle(terms.Lifecycle)
            && string.Equals(terms.TermsFingerprint, fingerprint, StringComparison.Ordinal)
            && terms.ParticipationDeadline == campaign.ParticipationDeadline;
    }

    private async Task<CampaignParticipationTerms?> TryGetTermsAsync(Guid campaignId, long revisionNumber,
        CancellationToken token, bool requireCurrentScope = false)
    {
        try
        {
            return requireCurrentScope
                ? await contracts.GetCurrentParticipationTermsAsync(campaignId, revisionNumber, token)
                : await contracts.GetParticipationTermsAsync(campaignId, revisionNumber, token);
        }
        catch (ContractOperationException)
        {
            return null;
        }
    }

    private async Task<SellerParticipationLetter> ToLetterAsync(CampaignParticipationRequest r, bool current,
        DateTimeOffset now, CancellationToken token)
    {
        var hasContract = await db.Set<CampaignContractRevision>().AsNoTracking()
            .AnyAsync(x => x.CampaignId == r.CampaignId && x.RevisionNumber == r.CampaignRevision, token);
        var terms = hasContract ? await TryGetTermsAsync(r.CampaignId, r.CampaignRevision, token) : null;
        // Read authority and response authority are distinct. Never return a document that
        // does not belong to this durable letter, even when the caller owns the request.
        var termsMatch = terms is not null && terms.RevisionNumber == r.CampaignRevision
            && string.Equals(terms.TermsFingerprint, r.TermsFingerprint, StringComparison.Ordinal)
            && terms.ParticipationDeadline == r.ResponseDeadline;
        var termsCurrent = termsMatch && IsActiveLifecycle(terms!.Lifecycle);
        var termsStale = hasContract && (!current || !termsCurrent);
        var requestOpen = current && r.Status == CampaignParticipationStatuses.Pending && now < r.ResponseDeadline;
        var proposals = await db.Set<CampaignGiftReplacementProposal>().AsNoTracking()
            .Where(x => x.RequestId == r.RequestId).OrderByDescending(x => x.ProposalVersion)
            .ToArrayAsync(token);
        var history = proposals.Select(p => ToProposalView(p, r.Status, current, now)).ToArray();
        var pending = history.FirstOrDefault(v => v.Status == GiftReplacementProposalStatuses.Pending);
        var agreement = await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
            .Where(x => x.RequestId == r.RequestId).OrderBy(x => x.ApprovedAt).FirstOrDefaultAsync(token);
        var allow = termsMatch && terms!.AllowSellerGiftReplacement;
        var giftSupplier = Roles(r.Roles).Contains(PromotionParticipationRoles.GiftSupplier, StringComparer.Ordinal);
        var canPropose = allow && termsCurrent && requestOpen && giftSupplier && pending is null;
        SellerGiftReplacementRow[] replaceable = [];
        if (allow && termsCurrent && requestOpen && giftSupplier)
        {
            var commitments = await db.Set<CampaignGiftCommitment>().AsNoTracking()
                .Where(x => x.RevisionId == terms.RevisionId && x.SupplierPartyId == r.SellerPartyId)
                .OrderBy(x => x.CommitmentId).ToArrayAsync(token);
            replaceable = commitments.Select(c => new SellerGiftReplacementRow(
                c.GiftItemId ?? c.TierGiftId!.Value, c.BenefitId,
                c.TierGiftId is null ? null : FindTierId(terms.Document, c.BenefitId, c.TierGiftId.Value),
                c.RowKind, c.ReferenceOfferId, c.BundleId, c.BundleRevision, c.Quantity)).ToArray();
        }
        var canRespond = current && r.IsOpen(now) && (!hasContract || termsCurrent);
        var canAccept = canRespond && termsCurrent && pending is null;
        return new SellerParticipationLetter(r.RequestId, r.CampaignId, r.CampaignName, r.EffectiveFrom,
            r.EffectiveTo, r.ResponseDeadline, Status(r, now, current), Roles(r.Roles), r.CreatedAt,
            r.RespondedAt, canRespond, canAccept, termsMatch ? terms : null, termsStale,
            allow, canPropose, replaceable, pending, history,
            agreement is null ? null : ToAgreementView(agreement));
    }

    private static bool IsActiveLifecycle(string lifecycle) =>
        lifecycle is CampaignContractLifecycles.Confirmed or CampaignContractLifecycles.Published
            or CampaignContractLifecycles.Active;

    private async Task<CommercialCampaign> RequireCampaignAsync(PromotionCampaignScope scope, bool tracked, CancellationToken token)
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

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
