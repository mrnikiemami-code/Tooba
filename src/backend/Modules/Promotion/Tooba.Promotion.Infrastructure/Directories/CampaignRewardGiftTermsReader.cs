using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardSupplierStamp(Guid RevisionId, Guid SellerId, Guid RequestId,
    long RevisionNumber, string ContractFingerprint, DateTimeOffset Deadline, DateTimeOffset? RespondedAt,
    string Roles, bool AllowReplacement);
internal sealed record RewardAgreementStamp(Guid RevisionId, Guid SellerId, Guid RowId, Guid AgreementId,
    Guid RequestId, Guid ProposalId, int ProposalVersion, string Fingerprint, bool ProposalApproved);
internal sealed record RewardAgreementEconomics(Guid AgreementId, Guid ProposalId, Guid RequestId,
    Guid CampaignId, long CampaignRevision, Guid RevisionId, string TermsFingerprint, string OriginalTermsFingerprint,
    string ProposedTermsFingerprint, Guid SellerPartyId, int ProposalVersion, Guid BenefitId, Guid? TierId,
    Guid? GiftItemId, Guid? TierGiftId, string RowKind, Guid ReferenceOfferId, Guid? BundleId, long? BundleRevision,
    decimal Quantity, string Authority, Guid PlanId, string Market, string Currency, int CurrencyDecimalPlaces,
    int SalesChannel, Guid PriceId, long UnitPriceMinor, long TotalMinor, long CustomerChargeMinor, DateTimeOffset ApprovedAt);
internal sealed record RewardGiftBindings(IReadOnlyList<RewardSupplierStamp> Suppliers,
    IReadOnlyList<RewardAgreementStamp> Agreements);
internal sealed record RewardGiftRead(
    IReadOnlyDictionary<Guid, IReadOnlyList<CampaignRewardEffectiveGift>> Gifts,
    IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> SupplierScope, RewardGiftBindings Bindings,
    IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? RowScope = null);

// No replacement is shared in the immutable cache. Both original and approved economics are
// server-owned and independent of today's selling price, stock or the buyer's choice.
internal sealed class CampaignRewardGiftTermsReader(PromotionDbContext db, ICurrentCommerceContext commerce)
{
    internal async Task<RewardGiftRead> ReadAsync(PreparedCartEligibility prepared,
        IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots, CampaignRewardWorkBudget budget, CancellationToken token,
        IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? requestedIds = null)
    {
        RequireContext(prepared);
        var marketplace = prepared.Context.Edition.Edition == ToobaEdition.Marketplace;
        var requested = snapshots.Values.ToDictionary(x => x.Terms.RevisionId, x => x.Terms.Gifts
            .Where(g => requestedIds is null || requestedIds.TryGetValue(x.Terms.RevisionId, out var ids)
                && ids.Contains(g.CommitmentId)).ToArray());
        var scope = snapshots.Values.Where(x => marketplace && x.Terms.SellerPartyId is null && requested[x.Terms.RevisionId].Length > 0)
            .ToDictionary(x => x.Terms.RevisionId,
                x => (IReadOnlySet<Guid>)requested[x.Terms.RevisionId].Select(g => g.SupplierPartyId).ToHashSet());
        var rowScope = scope.Keys.ToDictionary(id => id, id => (IReadOnlySet<Guid>)requested[id]
            .Select(g => g.GiftItemId ?? g.TierGiftId!.Value).ToHashSet());
        var bindings = await ReadBindingsAsync(scope, rowScope, budget, token);
        var agreements = new Dictionary<Guid, RewardAgreementEconomics>();
        var shares = new List<CampaignGiftReplacementShare>();
        foreach (var chunk in bindings.Agreements.Where(a => a.ProposalApproved
            && scope[a.RevisionId].Contains(a.SellerId)).Select(a => a.AgreementId).Distinct().Chunk(200))
        {
            var rows = await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
                .Where(a => chunk.Contains(a.AgreementId))
                .Select(a => new RewardAgreementEconomics(a.AgreementId, a.ProposalId, a.RequestId, a.CampaignId,
                    a.CampaignRevision, a.RevisionId, a.TermsFingerprint, a.OriginalTermsFingerprint,
                    a.ProposedTermsFingerprint, a.SellerPartyId, a.ProposalVersion, a.BenefitId, a.TierId,
                    a.GiftItemId, a.TierGiftId, a.RowKind, a.ReferenceOfferId, a.BundleId, a.BundleRevision,
                    a.Quantity, a.Authority, a.PlanId, a.Market, a.Currency, a.CurrencyDecimalPlaces,
                    a.SalesChannel, a.PriceId, a.UnitPriceMinor, a.TotalMinor, a.CustomerChargeMinor, a.ApprovedAt))
                .Take(budget.BoundedTake()).ToArrayAsync(token);
            budget.ChargeWork(rows.LongLength);
            foreach (var row in rows) agreements.Add(row.AgreementId, row);
            var allocationRows = await db.Set<CampaignGiftReplacementShare>().AsNoTracking()
                .Where(s => chunk.Contains(s.AgreementId)).Take(budget.BoundedTake()).ToArrayAsync(token);
            budget.ChargeWork(allocationRows.LongLength);
            shares.AddRange(allocationRows);
        }
        var sharesByAgreement = shares.ToLookup(s => s.AgreementId);
        var bySupplier = bindings.Suppliers.ToLookup(s => (s.RevisionId, s.SellerId));
        var byRow = bindings.Agreements.ToLookup(a => (a.RevisionId, a.RowId));
        var output = new Dictionary<Guid, IReadOnlyList<CampaignRewardEffectiveGift>>();
        foreach (var read in snapshots.Values)
        {
            token.ThrowIfCancellationRequested();
            var terms = read.Terms;
            var verified = new List<CampaignRewardEffectiveGift>();
            var tierIds = terms.Document.Benefits.SelectMany(b => b.Tiers)
                .SelectMany(t => t.Gifts.Select(g => (g.RowId, t.TierId))).ToDictionary(x => x.RowId, x => x.TierId);
            foreach (var gift in requested[terms.RevisionId])
            {
                if (gift.Market != prepared.Cart.Market || gift.Currency != terms.Document.Currency
                    || gift.CurrencyScale != terms.CurrencyScale || gift.SalesChannel != (int)prepared.Cart.Channel)
                    continue;
                if (marketplace && terms.SellerPartyId is Guid seller && seller != gift.SupplierPartyId)
                    continue;
                if (!scope.ContainsKey(terms.RevisionId))
                {
                    verified.Add(new(gift, gift, null, null, null, null));
                    continue;
                }
                var admissions = bySupplier[(terms.RevisionId, gift.SupplierPartyId)].ToArray();
                if (admissions.Length != 1) continue;
                var admission = admissions[0];
                if (admission.ContractFingerprint != terms.TermsFingerprint) continue;
                var rowId = gift.GiftItemId ?? gift.TierGiftId!.Value;
                var overlays = byRow[(terms.RevisionId, rowId)].ToArray();
                if (overlays.Length == 0)
                {
                    verified.Add(new(gift, gift, admission.RequestId, null, null, null));
                    continue;
                }
                if (overlays.Length != 1 || !admission.AllowReplacement) continue;
                var overlay = overlays[0];
                if (!overlay.ProposalApproved || overlay.SellerId != gift.SupplierPartyId
                    || overlay.RequestId != admission.RequestId || !agreements.TryGetValue(overlay.AgreementId, out var agreement))
                    continue;
                Guid? tier = gift.TierGiftId is Guid tierRow && tierIds.TryGetValue(tierRow, out var tierId) ? tierId : null;
                var effective = ApplyApproved(terms, gift, tier, admission, overlay, agreement,
                    sharesByAgreement[overlay.AgreementId].ToArray());
                if (effective is not null)
                    verified.Add(new(gift, effective, admission.RequestId, overlay.AgreementId,
                        overlay.Fingerprint, overlay.ProposalVersion));
            }
            output.Add(terms.RevisionId, verified.AsReadOnly());
        }
        RequireContext(prepared);
        return new(output, scope, bindings, rowScope);
    }

    // Only identity/version/authorization is reread; immutable economics/shares are not.
    internal async Task<IReadOnlySet<Guid>> VerifyAsync(PreparedCartEligibility prepared, RewardGiftRead prior,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        RequireContext(prepared);
        var current = await ReadBindingsAsync(prior.SupplierScope, prior.RowScope
            ?? new Dictionary<Guid, IReadOnlySet<Guid>>(), budget, token);
        var oldRequests = prior.Bindings.Suppliers.ToHashSet();
        var newRequests = current.Suppliers.ToHashSet();
        var oldAgreements = prior.Bindings.Agreements.ToHashSet();
        var newAgreements = current.Agreements.ToHashSet();
        var changed = oldRequests.Except(newRequests).Concat(newRequests.Except(oldRequests)).Select(s => s.RevisionId)
            .Concat(oldAgreements.Except(newAgreements).Concat(newAgreements.Except(oldAgreements)).Select(a => a.RevisionId)).ToHashSet();
        RequireContext(prepared);
        return changed;
    }

    private async Task<RewardGiftBindings> ReadBindingsAsync(IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> scope,
        IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> rowScope, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var suppliers = new List<RewardSupplierStamp>();
        var agreements = new List<RewardAgreementStamp>();
        foreach (var chunk in scope.SelectMany(p => p.Value.Select(id => (Revision: p.Key, Key: id))).Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            var query = from r in db.Set<CampaignContractRevision>().AsNoTracking()
                join c in db.Set<CommercialCampaign>().AsNoTracking() on r.CampaignId equals c.CampaignId
                join p in db.Set<CampaignParticipationRequest>().AsNoTracking() on r.CampaignId equals p.CampaignId
                where r.SellerPartyId == null && c.SellerPartyId == null
                    && c.Status == CampaignStatuses.Confirmed && c.ConfirmedRevision == r.RevisionNumber
                    && c.ParticipationFingerprint == r.TermsFingerprint
                    && p.CampaignRevision == r.RevisionNumber && p.TermsFingerprint == r.TermsFingerprint
                    && p.ResponseDeadline == r.ParticipationDeadline && p.Status == CampaignParticipationStatuses.Accepted
                    && p.RespondedAt.HasValue && p.RespondedAt < p.ResponseDeadline
                select new { r.RevisionId, p.SellerPartyId, p.RequestId, r.RevisionNumber,
                    p.TermsFingerprint, p.ResponseDeadline, p.RespondedAt, p.Roles, r.AllowSellerGiftReplacement };
            var requests = await ExactPairs(query, chunk, p => p.RevisionId, p => p.SellerPartyId)
                .Take(budget.BoundedTake()).ToArrayAsync(token);
            budget.ChargeWork(requests.LongLength);
            suppliers.AddRange(requests.Where(p => p.Roles.Split(',').Contains(PromotionParticipationRoles.GiftSupplier))
                .Select(p => new RewardSupplierStamp(p.RevisionId, p.SellerPartyId, p.RequestId, p.RevisionNumber,
                    p.TermsFingerprint, p.ResponseDeadline, p.RespondedAt, p.Roles, p.AllowSellerGiftReplacement)));
        }
        // Scope exact revision/ROW rather than seller: a wrong seller or orphan approval
        // on an intended row must remain visible as a conflict, never ordinary absence.
        foreach (var chunk in rowScope.SelectMany(p => p.Value.Select(id => (Revision: p.Key, Key: id))).Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            var agreementQuery = ExactPairs(db.Set<CampaignGiftReplacementAgreement>().AsNoTracking(), chunk,
                a => a.RevisionId, a => a.GiftItemId ?? a.TierGiftId ?? Guid.Empty);
            var rows = from a in agreementQuery
                join p in db.Set<CampaignGiftReplacementProposal>().AsNoTracking() on a.ProposalId equals p.ProposalId into proposals
                from p in proposals.DefaultIfEmpty()
                select new { a.RevisionId, a.SellerPartyId, RowId = a.GiftItemId ?? a.TierGiftId ?? Guid.Empty,
                    a.AgreementId, a.RequestId, a.ProposalId, a.ProposalVersion, a.TermsFingerprint,
                    Approved = p != null && p.Status == GiftReplacementProposalStatuses.Approved && p.RequestId == a.RequestId
                        && p.RevisionId == a.RevisionId && p.CampaignId == a.CampaignId && p.CampaignRevision == a.CampaignRevision
                        && p.SellerPartyId == a.SellerPartyId && p.ProposalVersion == a.ProposalVersion
                        && p.TermsFingerprint == a.TermsFingerprint && p.OriginalTermsFingerprint == a.OriginalTermsFingerprint
                        && p.ProposedTermsFingerprint == a.ProposedTermsFingerprint
                        && p.BenefitId == a.BenefitId && p.TierId == a.TierId && p.GiftItemId == a.GiftItemId
                        && p.TierGiftId == a.TierGiftId && p.DecidedAt == a.ApprovedAt };
            var orphanQuery = ExactPairs(db.Set<CampaignGiftReplacementProposal>().AsNoTracking(), chunk,
                p => p.RevisionId, p => p.GiftItemId ?? p.TierGiftId ?? Guid.Empty);
            var orphans = orphanQuery.Where(p => p.Status == GiftReplacementProposalStatuses.Approved
                    && !db.Set<CampaignGiftReplacementAgreement>().Any(a => a.ProposalId == p.ProposalId))
                .Select(p => new { p.RevisionId, p.SellerPartyId, RowId = p.GiftItemId ?? p.TierGiftId ?? Guid.Empty,
                    AgreementId = Guid.Empty, p.RequestId, p.ProposalId, p.ProposalVersion, p.TermsFingerprint, Approved = false });
            var stamps = await rows.Concat(orphans).Take(budget.BoundedTake()).ToArrayAsync(token);
            budget.ChargeWork(stamps.LongLength);
            agreements.AddRange(stamps.Select(a => new RewardAgreementStamp(a.RevisionId, a.SellerPartyId, a.RowId,
                a.AgreementId, a.RequestId, a.ProposalId, a.ProposalVersion, a.TermsFingerprint, a.Approved)));
        }
        return new(suppliers, agreements);
    }

    // EF-translatable grouped exact pairs, parameterized by captured revision and keys.
    // No revision × seller/row Cartesian filter followed by client-side authorization.
    internal static IQueryable<T> ExactPairs<T>(IQueryable<T> query, IEnumerable<(Guid Revision, Guid Key)> pairs,
        Expression<Func<T, Guid>> revision, Expression<Func<T, Guid>> key)
    {
        var parameter = Expression.Parameter(typeof(T), "row");
        var revisionBody = new ReplaceParameter(revision.Parameters[0], parameter).Visit(revision.Body)!;
        var keyBody = new ReplaceParameter(key.Parameters[0], parameter).Visit(key.Body)!;
        Expression predicate = Expression.Constant(false);
        foreach (var group in pairs.GroupBy(p => p.Revision))
        {
            Guid id = group.Key;
            Guid[] ids = group.Select(p => p.Key).Distinct().ToArray();
            Expression<Func<Guid>> revisionValue = () => id;
            Expression<Func<Guid, bool>> contains = value => ids.Contains(value);
            var match = new ReplaceParameter(contains.Parameters[0], keyBody).Visit(contains.Body)!;
            predicate = Expression.OrElse(predicate, Expression.AndAlso(Expression.Equal(revisionBody, revisionValue.Body), match));
        }
        return query.Where(Expression.Lambda<Func<T, bool>>(predicate, parameter));
    }

    private sealed class ReplaceParameter(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : base.VisitParameter(node);
    }

    internal static CampaignRewardGiftCommitment? ApplyApproved(CampaignRewardSnapshotTerms terms,
        CampaignRewardGiftCommitment original, Guid? tier, RewardSupplierStamp admission, RewardAgreementStamp stamp,
        RewardAgreementEconomics agreement, IReadOnlyList<CampaignGiftReplacementShare> shares)
    {
        if (!stamp.ProposalApproved || stamp.RevisionId != terms.RevisionId || stamp.SellerId != original.SupplierPartyId
            || stamp.RowId != (original.GiftItemId ?? original.TierGiftId) || !admission.AllowReplacement
            || admission.RevisionId != terms.RevisionId || admission.SellerId != original.SupplierPartyId
            || admission.ContractFingerprint != terms.TermsFingerprint || stamp.RequestId != admission.RequestId
            || agreement.AgreementId != stamp.AgreementId || agreement.ProposalId != stamp.ProposalId
            || agreement.RequestId != admission.RequestId || agreement.CampaignId != terms.CampaignId
            || agreement.CampaignRevision != admission.RevisionNumber || agreement.RevisionId != terms.RevisionId
            || agreement.SellerPartyId != original.SupplierPartyId || agreement.BenefitId != original.BenefitId
            || agreement.TierId != tier || agreement.GiftItemId != original.GiftItemId || agreement.TierGiftId != original.TierGiftId
            || agreement.Quantity != original.Quantity || agreement.Authority != original.Authority
            || agreement.PlanId != original.PlanId || agreement.Market != original.Market
            || agreement.Currency != original.Currency || agreement.CurrencyDecimalPlaces != original.CurrencyScale
            || agreement.SalesChannel != original.SalesChannel || agreement.CustomerChargeMinor != 0
            || agreement.ReferenceOfferId == Guid.Empty || agreement.PriceId == Guid.Empty
            || agreement.ProposalVersion < 1 || agreement.ApprovedAt != admission.RespondedAt
            || agreement.TermsFingerprint != stamp.Fingerprint || agreement.ProposalVersion != stamp.ProposalVersion
            || agreement.RowKind is not ("offer" or "bundle")
            || (agreement.RowKind == "offer" ? agreement.BundleId is not null || agreement.BundleRevision is not null
                : agreement.BundleId is null || agreement.BundleId == Guid.Empty || agreement.BundleRevision is not > 0
                    || agreement.Quantity != decimal.Truncate(agreement.Quantity))
            || shares.Count != original.Shares.Count || shares.Any(s => s.AgreementId != agreement.AgreementId
                || s.RevisionId != terms.RevisionId || s.ShareId == Guid.Empty))
            return null;
        try
        {
            if (CampaignContractRules.ComputeAuthorizedGiftValueMinor(agreement.UnitPriceMinor,
                    agreement.Quantity, "per_unit") != agreement.TotalMinor) return null;
            var amounts = CampaignContractRules.AllocateShares(agreement.TotalMinor,
                original.Shares.Select(s => (int?)s.ShareBps).ToArray());
            var ordered = shares.OrderBy(s => s.AllocationOrder).ToArray();
            for (var i = 0; i < ordered.Length; i++)
            {
                var a = ordered[i]; var o = original.Shares[i];
                if (a.AllocationOrder != o.AllocationOrder || a.AllocationId != o.AllocationId || a.PartyType != o.PartyType
                    || a.PartyId != o.PartyId || a.ShareBps != o.ShareBps || a.ShareAmountMinor != amounts[i]) return null;
            }
            var effective = original with { CommitmentId = agreement.AgreementId, RowKind = agreement.RowKind,
                ReferenceOfferId = agreement.ReferenceOfferId, BundleId = agreement.BundleId, BundleRevision = agreement.BundleRevision,
                PriceId = agreement.PriceId, UnitPriceMinor = agreement.UnitPriceMinor, TotalMinor = agreement.TotalMinor,
                CommittedAt = agreement.ApprovedAt, Shares = ordered.Select(s => new CampaignRewardGiftShare(s.ShareId,
                    s.AllocationId, s.AllocationOrder, s.PartyType, s.PartyId, s.ShareBps, s.ShareAmountMinor)).ToArray() };
            var originalFingerprint = GiftReplacementTerms.Fingerprint(ToSide(terms.RevisionId, tier, original));
            var effectiveFingerprint = GiftReplacementTerms.Fingerprint(ToSide(terms.RevisionId, tier, effective));
            return originalFingerprint == agreement.OriginalTermsFingerprint
                && effectiveFingerprint == agreement.ProposedTermsFingerprint
                && GiftReplacementTerms.CombineFingerprint(admission.RequestId, terms.RevisionId, original.SupplierPartyId,
                    originalFingerprint, effectiveFingerprint) == agreement.TermsFingerprint ? effective : null;
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        { return null; }
    }

    private static GiftReplacementSideTerms ToSide(Guid revision, Guid? tier, CampaignRewardGiftCommitment gift) =>
        new(revision, gift.BenefitId, tier, gift.GiftItemId ?? gift.TierGiftId!.Value, gift.RowKind,
            gift.ReferenceOfferId, gift.BundleId, gift.BundleRevision, gift.Quantity, gift.Authority, gift.PlanId,
            gift.Market, gift.Currency, gift.CurrencyScale, gift.SalesChannel, gift.PriceId, gift.UnitPriceMinor,
            gift.TotalMinor, 0L, gift.Shares.Select(s => new GiftReplacementShareTerms(s.AllocationId,
                s.AllocationOrder, s.PartyType, s.PartyId, s.ShareBps, s.ShareAmountMinor)).ToArray());

    private void RequireContext(PreparedCartEligibility prepared)
    {
        if (!ReferenceEquals(prepared.Context, EligibilityCommerceScope.Require(commerce)))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardGiftContextChanged);
    }
}
