using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignParticipationStore
{
    public async Task<SellerGiftReplacementQuoteView> QuoteGiftReplacementAsync(Guid sellerPartyId,
        Guid requestId, Guid giftRowId, string proposedRowKind, Guid proposedReferenceOfferId,
        Guid? proposedBundleId, long? proposedBundleRevision, CancellationToken token)
    {
        if (sellerPartyId == Guid.Empty || requestId == Guid.Empty || giftRowId == Guid.Empty
            || proposedReferenceOfferId == Guid.Empty) Invalid();
        var kind = NormalizeRowKind(proposedRowKind, proposedBundleId, proposedBundleRevision);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: false, token);
        var now = clock.UtcNow;
        var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null), false, token);
        var terms = await RequireReplacementTermsAsync(request, campaign, now, token);
        var quote = await contracts.QuoteGiftReplacementAsync(request.CampaignId, request.CampaignRevision,
            sellerPartyId, giftRowId, kind, proposedReferenceOfferId,
            kind == "bundle" ? proposedBundleId : null, kind == "bundle" ? proposedBundleRevision : null, token);
        var combined = GiftReplacementTerms.CombineFingerprint(request.RequestId, terms.RevisionId,
            sellerPartyId, quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint);
        if (quote.CampaignId != request.CampaignId || quote.CampaignRevision != request.CampaignRevision
            || quote.RevisionId != terms.RevisionId || quote.SellerPartyId != sellerPartyId
            || quote.ResponseDeadline != request.ResponseDeadline
            || quote.Original.GiftRowId != giftRowId || quote.Proposed.GiftRowId != giftRowId
            || quote.Original.BenefitId != quote.Proposed.BenefitId || quote.Original.TierId != quote.Proposed.TierId)
            throw Rejected();
        await tx.CommitAsync(token);
        return new SellerGiftReplacementQuoteView(request.RequestId, request.CampaignId,
            request.CampaignRevision, terms.RevisionId, terms.TermsFingerprint, request.ResponseDeadline,
            sellerPartyId, giftRowId, quote.Original.BenefitId, quote.Original.TierId, quote.Original,
            quote.Proposed, quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint, combined);
    }

    public async Task<SellerParticipationLetter> SubmitGiftReplacementAsync(Guid sellerPartyId, Guid requestId,
        GiftReplacementSubmission submission, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (sellerPartyId == Guid.Empty || requestId == Guid.Empty || submission is null
            || submission.GiftRowId == Guid.Empty || submission.ProposedReferenceOfferId == Guid.Empty
            || !ValidFingerprint(submission.OriginalTermsFingerprint)
            || !ValidFingerprint(submission.ProposedTermsFingerprint)
            || !ValidFingerprint(submission.TermsFingerprint))
            Invalid();
        var kind = NormalizeRowKind(submission.ProposedRowKind, submission.ProposedBundleId,
            submission.ProposedBundleRevision);
        var bundleId = kind == "bundle" ? submission.ProposedBundleId : null;
        var bundleRevision = kind == "bundle" ? submission.ProposedBundleRevision : null;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: true, token);
            var now = clock.UtcNow;
            var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null),
                false, token);
            var terms = await RequireReplacementTermsAsync(request, campaign, now, token);
            var existingPending = await db.Set<CampaignGiftReplacementProposal>()
                .Where(x => x.RequestId == requestId && x.Status == GiftReplacementProposalStatuses.Pending)
                .ToArrayAsync(token);
            if (existingPending.Length > 0)
            {
                // Idempotent retry of the exact still-pending display returns the same proposal;
                // any different competing proposal requires withdrawing the pending one first.
                var same = existingPending.SingleOrDefault(p =>
                    p.TermsFingerprint == submission.TermsFingerprint
                    && p.OriginalTermsFingerprint == submission.OriginalTermsFingerprint
                    && p.ProposedTermsFingerprint == submission.ProposedTermsFingerprint
                    && p.GiftRowId == submission.GiftRowId && p.ProposedRowKind == kind
                    && p.ProposedReferenceOfferId == submission.ProposedReferenceOfferId
                    && p.ProposedBundleId == bundleId && p.ProposedBundleRevision == bundleRevision);
                if (same is null) throw Rejected();
                await tx.CommitAsync(token);
                db.ChangeTracker.Clear();
                return await GetLetterAsync(sellerPartyId, requestId, token);
            }
            var quote = await contracts.QuoteGiftReplacementAsync(request.CampaignId, request.CampaignRevision,
                sellerPartyId, submission.GiftRowId, kind, submission.ProposedReferenceOfferId, bundleId,
                bundleRevision, token);
            RequireMatchingQuote(request, terms, quote, submission.OriginalTermsFingerprint,
                submission.ProposedTermsFingerprint, submission.TermsFingerprint, sellerPartyId,
                submission.GiftRowId);
            var latestVersion = await db.Set<CampaignGiftReplacementProposal>().AsNoTracking()
                .Where(x => x.RequestId == requestId).OrderByDescending(x => x.ProposalVersion)
                .Select(x => (int?)x.ProposalVersion).FirstOrDefaultAsync(token) ?? 0;
            var proposal = CampaignGiftReplacementProposal.Create(ids.NewId(), request.RequestId,
                request.CampaignId, request.CampaignRevision, terms.RevisionId, submission.TermsFingerprint,
                quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint, sellerPartyId,
                latestVersion + 1, quote.Original.BenefitId, quote.Original.TierId,
                quote.Original.TierId is null ? submission.GiftRowId : null,
                quote.Original.TierId is not null ? submission.GiftRowId : null,
                quote.Original.RowKind, quote.Original.ReferenceOfferId, quote.Original.BundleId,
                quote.Original.BundleRevision, quote.Proposed.RowKind, quote.Proposed.ReferenceOfferId,
                quote.Proposed.BundleId, quote.Proposed.BundleRevision, quote.Original.Quantity,
                quote.Proposed.Authority, quote.Proposed.PlanId, quote.Proposed.Market, quote.Proposed.Currency,
                quote.Proposed.CurrencyDecimalPlaces, quote.Proposed.SalesChannel, quote.Proposed.PriceId,
                quote.Proposed.UnitPriceMinor, quote.Proposed.TotalMinor, quote.Proposed.CustomerChargeMinor,
                quote.OriginalTermsJson, quote.ProposedTermsJson, request.ResponseDeadline, sellerPartyId, now);
            db.Set<CampaignGiftReplacementProposal>().Add(proposal);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            db.ChangeTracker.Clear();
            return await GetLetterAsync(sellerPartyId, requestId, token);
        }
        catch (ContractOperationException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            await SafeRollbackAsync(tx, token);
            throw Rejected();
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            db.ChangeTracker.Clear();
            await SafeRollbackAsync(tx, token);
            throw Rejected();
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<SellerParticipationLetter> WithdrawGiftReplacementAsync(Guid sellerPartyId, Guid requestId,
        Guid proposalId, int proposalVersion, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (sellerPartyId == Guid.Empty || requestId == Guid.Empty || proposalId == Guid.Empty
            || proposalVersion < 1) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var request = await RequireOwnedRequestAsync(sellerPartyId, requestId, tracked: true, token);
            var now = clock.UtcNow;
            var proposal = await db.Set<CampaignGiftReplacementProposal>().SingleOrDefaultAsync(
                x => x.ProposalId == proposalId && x.RequestId == requestId
                    && x.SellerPartyId == sellerPartyId, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.GiftReplacementProposalMissing);
            if (proposal.Status == GiftReplacementProposalStatuses.Withdrawn
                && proposal.ProposalVersion == proposalVersion)
            {
                await tx.CommitAsync(token);
                db.ChangeTracker.Clear();
                return await GetLetterAsync(sellerPartyId, requestId, token);
            }
            if (!proposal.IsPending || proposal.ProposalVersion != proposalVersion) throw Rejected();
            var campaign = await RequireCampaignAsync(new PromotionCampaignScope(request.CampaignId, null),
                false, token);
            if (!request.IsOpen(now) || !await IsCurrentAsync(campaign, request.CampaignRevision,
                request.TermsFingerprint, token))
                throw Rejected();
            proposal.Withdraw(now);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            db.ChangeTracker.Clear();
            return await GetLetterAsync(sellerPartyId, requestId, token);
        }
        catch (ContractOperationException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            db.ChangeTracker.Clear();
            await SafeRollbackAsync(tx, token);
            throw Rejected();
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public Task<CampaignGiftReplacementDecisionReceipt> ApproveGiftReplacementAsync(
        CampaignCustomerEditScope scope, Guid requestId, Guid proposalId, int proposalVersion,
        string termsFingerprint, CancellationToken token) =>
        DecideGiftReplacementAsync(scope, requestId, proposalId, proposalVersion, termsFingerprint,
            approve: true, token);

    public Task<CampaignGiftReplacementDecisionReceipt> RejectGiftReplacementAsync(
        CampaignCustomerEditScope scope, Guid requestId, Guid proposalId, int proposalVersion,
        string termsFingerprint, CancellationToken token) =>
        DecideGiftReplacementAsync(scope, requestId, proposalId, proposalVersion, termsFingerprint,
            approve: false, token);

    private async Task<CampaignGiftReplacementDecisionReceipt> DecideGiftReplacementAsync(
        CampaignCustomerEditScope scope, Guid requestId, Guid proposalId, int proposalVersion,
        string termsFingerprint, bool approve, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope is null || scope.Campaign is null || scope.ActorUserId == Guid.Empty
            || scope.Campaign.CampaignId == Guid.Empty || scope.Campaign.CallerSellerId == Guid.Empty
            || scope.Campaign.OwnerSellerId == Guid.Empty || requestId == Guid.Empty
            || proposalId == Guid.Empty || proposalVersion < 1
            || !ValidFingerprint(termsFingerprint))
            Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var now = clock.UtcNow;
            var campaign = await RequireCampaignAsync(scope.Campaign, tracked: false, token);
            // Platform scope is exact ownership, never the internal wildcard.
            if (campaign.SellerPartyId != scope.Campaign.EffectiveOwnerSellerId)
                throw new ContractOperationException(PromotionErrorCodes.Missing);
            var request = await db.CampaignParticipationRequests.SingleOrDefaultAsync(
                x => x.RequestId == requestId && x.CampaignId == campaign.CampaignId, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.ParticipationRequestMissing);
            var proposal = await db.Set<CampaignGiftReplacementProposal>().SingleOrDefaultAsync(
                x => x.ProposalId == proposalId && x.RequestId == requestId
                    && x.CampaignId == campaign.CampaignId, token)
                ?? throw new ContractOperationException(PromotionErrorCodes.GiftReplacementProposalMissing);
            if (proposal.SellerPartyId != request.SellerPartyId)
                throw new ContractOperationException(PromotionErrorCodes.GiftReplacementProposalMissing);
            var expectedDecision = approve
                ? GiftReplacementProposalStatuses.Approved : GiftReplacementProposalStatuses.Rejected;
            if (proposal.Status == expectedDecision && proposal.ProposalVersion == proposalVersion
                && proposal.TermsFingerprint == termsFingerprint)
            {
                CampaignGiftReplacementAgreement? existing = null;
                if (approve)
                    existing = await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
                        .SingleOrDefaultAsync(x => x.ProposalId == proposal.ProposalId, token)
                        ?? throw Rejected();
                await tx.CommitAsync(token);
                return Receipt(request, proposal, proposal.Status,
                    existing is null ? null : ToAgreementView(existing));
            }
            if (proposal.Status != GiftReplacementProposalStatuses.Pending
                || proposal.ProposalVersion != proposalVersion
                || proposal.TermsFingerprint != termsFingerprint)
                throw Rejected();
            if (!request.IsOpen(now) || !await IsCurrentAsync(campaign, request.CampaignRevision,
                request.TermsFingerprint, token))
                throw Rejected();
            var terms = await TryGetTermsAsync(request.CampaignId, request.CampaignRevision, token);
            if (terms is null || !IsActiveLifecycle(terms.Lifecycle) || !terms.AllowSellerGiftReplacement
                || terms.RevisionNumber != proposal.CampaignRevision || terms.RevisionId != proposal.RevisionId
                || !string.Equals(terms.TermsFingerprint, request.TermsFingerprint, StringComparison.Ordinal)
                || terms.ParticipationDeadline != request.ResponseDeadline)
                throw Rejected();
            if (!approve)
            {
                proposal.Reject(scope.ActorUserId, now);
                await db.SaveChangesAsync(token);
                await tx.CommitAsync(token);
                return Receipt(request, proposal, proposal.Status, null);
            }
            // Approval revalidates the exact original offer/bundle, availability, reference price,
            // currency scale, caps and recalculated shares through the owning contract store.
            var quote = await contracts.QuoteGiftReplacementAsync(request.CampaignId, request.CampaignRevision,
                proposal.SellerPartyId, proposal.GiftRowId, proposal.ProposedRowKind,
                proposal.ProposedReferenceOfferId, proposal.ProposedBundleId, proposal.ProposedBundleRevision,
                token);
            RequireMatchingQuote(request, terms, quote, proposal.OriginalTermsFingerprint,
                proposal.ProposedTermsFingerprint, proposal.TermsFingerprint, proposal.SellerPartyId,
                proposal.GiftRowId);
            if (quote.Original.BenefitId != proposal.BenefitId || quote.Original.TierId != proposal.TierId
                || quote.Proposed.BenefitId != proposal.BenefitId || quote.Proposed.TierId != proposal.TierId
                || quote.Proposed.Shares is null || quote.Proposed.Shares.Count == 0
                || quote.Proposed.TotalMinor <= 0)
                throw Rejected();
            proposal.Approve(scope.ActorUserId, now);
            var agreement = CampaignGiftReplacementAgreement.Create(ids.NewId(), proposal,
                scope.ActorUserId, now);
            db.Set<CampaignGiftReplacementAgreement>().Add(agreement);
            foreach (var share in quote.Proposed.Shares)
                db.Set<CampaignGiftReplacementShare>().Add(CampaignGiftReplacementShare.Create(ids.NewId(),
                    agreement.AgreementId, proposal.RevisionId, share.AllocationId, share.AllocationOrder,
                    share.PartyType, share.PartyId, share.ShareBps, share.ShareAmountMinor));
            // Approval finalizes participation atomically with the seller-specific agreement.
            request.Accept(now);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return Receipt(request, proposal, proposal.Status, ToAgreementView(agreement));
        }
        catch (ContractOperationException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            db.ChangeTracker.Clear();
            await SafeRollbackAsync(tx, token);
            throw Rejected();
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task<CampaignParticipationTerms> RequireReplacementTermsAsync(
        CampaignParticipationRequest request, CommercialCampaign campaign, DateTimeOffset now,
        CancellationToken token)
    {
        if (!request.IsOpen(now)) throw Rejected();
        if (!await IsCurrentAsync(campaign, request.CampaignRevision, request.TermsFingerprint, token))
            throw Rejected();
        var terms = await TryGetTermsAsync(request.CampaignId, request.CampaignRevision, token);
        if (terms is null || !IsActiveLifecycle(terms.Lifecycle)
            || terms.RevisionNumber != request.CampaignRevision
            || !string.Equals(terms.TermsFingerprint, request.TermsFingerprint, StringComparison.Ordinal)
            || terms.ParticipationDeadline != request.ResponseDeadline)
            throw Rejected();
        if (!terms.AllowSellerGiftReplacement) throw NotAllowed();
        if (!Roles(request.Roles).Contains(PromotionParticipationRoles.GiftSupplier, StringComparer.Ordinal))
            throw NotAllowed();
        return terms;
    }

    private static void RequireMatchingQuote(CampaignParticipationRequest request,
        CampaignParticipationTerms terms, CampaignGiftReplacementQuote quote, string originalFingerprint,
        string proposedFingerprint, string combinedFingerprint, Guid sellerPartyId, Guid giftRowId)
    {
        var combined = GiftReplacementTerms.CombineFingerprint(request.RequestId, terms.RevisionId,
            sellerPartyId, quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint);
        if (combined != combinedFingerprint
            || quote.OriginalTermsFingerprint != originalFingerprint
            || quote.ProposedTermsFingerprint != proposedFingerprint
            || quote.CampaignId != request.CampaignId || quote.CampaignRevision != request.CampaignRevision
            || quote.RevisionId != terms.RevisionId || quote.SellerPartyId != sellerPartyId
            || quote.ResponseDeadline != request.ResponseDeadline
            || quote.Original.GiftRowId != giftRowId || quote.Proposed.GiftRowId != giftRowId
            || quote.Original.BenefitId != quote.Proposed.BenefitId
            || quote.Original.TierId != quote.Proposed.TierId)
            throw Rejected();
    }

    private async Task InvalidateRequestProposalsAsync(Guid requestId, DateTimeOffset now, CancellationToken token)
    {
        var pending = await db.Set<CampaignGiftReplacementProposal>()
            .Where(x => x.RequestId == requestId && x.Status == GiftReplacementProposalStatuses.Pending)
            .ToArrayAsync(token);
        foreach (var proposal in pending) proposal.Invalidate(now);
    }

    private static string NormalizeRowKind(string? rowKind, Guid? bundleId, long? bundleRevision)
    {
        var kind = (rowKind ?? "").Trim().ToLowerInvariant();
        if (kind == "offer")
        {
            if (bundleId is not null || bundleRevision is not null) Invalid();
            return kind;
        }
        if (kind == "bundle")
        {
            if (bundleId is null || bundleId == Guid.Empty || bundleRevision is < 1) Invalid();
            return kind;
        }
        Invalid();
        return "";
    }

    private static CampaignGiftReplacementDecisionReceipt Receipt(CampaignParticipationRequest request,
        CampaignGiftReplacementProposal proposal, string proposalStatus,
        CampaignGiftReplacementAgreementView? agreement) =>
        new(proposal.CampaignId, proposal.CampaignRevision, proposal.RequestId, proposal.SellerPartyId,
            proposal.ProposalId, proposal.ProposalVersion, proposalStatus, request.Status,
            proposal.TermsFingerprint, proposal.OriginalTermsFingerprint, proposal.ProposedTermsFingerprint,
            agreement);

    private static SellerGiftReplacementProposalView ToProposalView(CampaignGiftReplacementProposal p,
        string requestStatus, bool current, DateTimeOffset now)
    {
        var status = p.Status;
        if (status == GiftReplacementProposalStatuses.Pending
            && (!current || requestStatus != CampaignParticipationStatuses.Pending
                || now >= p.ResponseDeadline))
            status = GiftReplacementProposalStatuses.Invalidated;
        var pending = status == GiftReplacementProposalStatuses.Pending;
        return new SellerGiftReplacementProposalView(p.ProposalId, p.RequestId, p.CampaignId,
            p.CampaignRevision, p.RevisionId, p.ProposalVersion, status, p.TermsFingerprint,
            p.OriginalTermsFingerprint, p.ProposedTermsFingerprint, p.BenefitId, p.TierId, p.GiftRowId,
            p.OriginalRowKind, p.OriginalReferenceOfferId, p.OriginalBundleId, p.OriginalBundleRevision,
            p.ProposedRowKind, p.ProposedReferenceOfferId, p.ProposedBundleId, p.ProposedBundleRevision,
            p.Quantity, p.Authority, p.PlanId, p.Market, p.Currency, p.CurrencyDecimalPlaces,
            p.SalesChannel, p.ProposedPriceId, p.ProposedUnitPriceMinor, p.ProposedTotalMinor,
            p.CustomerChargeMinor, GiftReplacementTerms.Parse(p.OriginalTermsJson),
            GiftReplacementTerms.Parse(p.ProposedTermsJson), p.ResponseDeadline, p.SubmittedByPartyId,
            p.SubmittedAt, pending ? null : p.DecidedByActorId, pending ? null : p.DecidedAt);
    }

    private static CampaignGiftReplacementAgreementView ToAgreementView(CampaignGiftReplacementAgreement a) =>
        new(a.AgreementId, a.ProposalId, a.RequestId, a.CampaignId, a.CampaignRevision, a.RevisionId,
            a.TermsFingerprint, a.SellerPartyId, a.ProposalVersion, a.BenefitId, a.TierId, a.GiftRowId,
            GiftReplacementTerms.Parse(a.OriginalTermsJson), GiftReplacementTerms.Parse(a.ProposedTermsJson),
            a.ApprovedByActorId, a.ApprovedAt);

    private static Guid? FindTierId(CampaignContractDocument document, Guid benefitId, Guid tierGiftId)
    {
        foreach (var benefit in document.Benefits ?? [])
        {
            if (benefit.BenefitId != benefitId) continue;
            foreach (var tier in benefit.Tiers ?? [])
            {
                if ((tier.Gifts ?? []).Any(row => row.RowId == tierGiftId)) return tier.TierId;
            }
        }
        return null;
    }

    private static bool ValidFingerprint(string? value) =>
        value is { Length: 64 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private static bool IsConcurrencyConflict(Exception ex) =>
        ex is DbUpdateConcurrencyException
        || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } }
        || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure };

    private static async Task SafeRollbackAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken token)
    {
        try
        {
            await tx.RollbackAsync(token);
        }
        catch (InvalidOperationException)
        {
            // A failed statement can already complete the EF transaction; preserve the original typed outcome.
        }
    }

    private static ContractOperationException Rejected() =>
        new(PromotionErrorCodes.GiftReplacementRejected);

    private static ContractOperationException NotAllowed() =>
        new(PromotionErrorCodes.GiftReplacementNotAllowed);
}
