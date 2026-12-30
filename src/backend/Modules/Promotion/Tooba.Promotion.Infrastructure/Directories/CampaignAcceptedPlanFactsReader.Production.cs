using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>External economic owner proof assembly, downstream of the actual complete
/// S12/S13 owner read. It cannot supply replacement merchandise, omit a candidate,
/// or transform diagnostic inputs into approvals. No default approval.</summary>
internal interface ICampaignAcceptedOwnerFactsAssembler
{
    Task<CampaignAcceptedOwnerAssembly?> PreflightAsync(CampaignPolicyScope scope, Guid actor,
        ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity expected,
        CampaignRewardWorkBudget budget, CancellationToken token);

    Task<CampaignAcceptedPlanFacts?> AssembleAsync(PromotionDbContext db,
        ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity expected,
        CampaignRewardBatchPreparation preparation, CampaignCompositionPartitionInput partition,
        string partitionVersion, CampaignAcceptedOwnerAssembly preflight, CampaignRewardWorkBudget budget, CancellationToken token);
}

/// <summary>Production accepted-facts entry point. Obtain the final-fenced S13 partition
/// once, in the already bounded reserve invocation, then attach independently approved
/// economic facts. All validation is before the local reserve transaction.</summary>
internal sealed class CampaignAcceptedPlanFactsReader(CampaignRewardBatchReader rewards,
    IEnumerable<ICampaignAcceptedOwnerFactsAssembler> assemblers, ICurrentAuthenticatedUser user,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores) : ICampaignAcceptedPlanFactsReader
{
    public async Task<CampaignAcceptedPlanFacts?> ReadAsync(PromotionDbContext db,
        ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity expected,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = stores.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null
            && store is not null && actor is Guid id && id != Guid.Empty && user.IsAuthenticated
            && actor == user.UserId && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && db.Database.CurrentTransaction is null
            && !db.ChangeTracker.Entries().Any();
        if (!Current() || request.GuestSecret is not null || request.CartVersion <= 0
            || expected.Edition != context!.Edition.Edition.ToString()) return null;
        var scope = new CampaignPolicyScope(expected.DeploymentId, context.Edition.Edition,
            expected.TenantId, expected.StoreId, expected.Market);
        if (!CampaignEconomicScopeAuthority.Matches(scope, context, store)) return null;
        var providers = assemblers.Take(2).ToArray();
        if (providers.Length != 1) return null; // no expensive candidate pass without external authority
        var preflight = await providers[0].PreflightAsync(scope, actor!.Value, request, expected, budget, token);
        if (preflight is null || !Current()) return null;

        var payment = request.Selections.Payment is { } selected
            ? new CampaignSelectedPaymentMethod(request.CartId, request.CartVersion, selected.Currency, selected.MethodId) : null;
        var batch = await rewards.ReadAcceptedCompleteAsync(request.CartId, request.CartVersion, actor!.Value,
            payment, request.Selections.Gifts, request.Selections.ShippingSelectionRevision,
            request.Selections.ProtectedCouponReference, budget, token);
        if (!Current() || batch.RequestStatus is not null || batch.CompositionProjection is not { } projection
            || projection.Scope != scope || projection.CartId != request.CartId
            || projection.CartVersion != request.CartVersion) return null;
        budget.ChargeWork(projection.Partitions.Count);
        var partitions = projection.Partitions.Where(p => p.Currency == expected.Currency
            && p.CurrencyScale == expected.CurrencyScale).Take(2).ToArray();
        if (partitions.Length != 1 || partitions[0].MerchandisePreparation is not
            { Status: CampaignSelectedMerchandiseStatus.Prepared, Basis: not null }) return null;
        var partition = partitions[0];
        var partitionVersion = CaptureVersion(batch, projection, partition, budget, token);
        if (partitionVersion is null) return null;
        var facts = await providers[0].AssembleAsync(db, request, expected, batch, partition, partitionVersion, preflight, budget, token);
        return Current() ? Bind(batch, projection, partition, partitionVersion, facts, budget, token) : null;
    }

    // Only the actual S13 pass supplies the merchandise basis, terms, price matrices and
    // gift facts. Economic publication/consent, capacity, shipping, payment, funding,
    // policy and owner proofs are still independently required by the accepted policy.
    internal static CampaignAcceptedPlanFacts? Bind(CampaignRewardBatchPreparation batch,
        CampaignCompositionBatchProjection projection, CampaignCompositionPartitionInput partition,
        string partitionVersion, CampaignAcceptedPlanFacts? facts, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (facts?.Candidates is not { Complete: true, Candidates: not null } set
            || facts.Authority is not { Complete: true } authority || facts.Owner is not { Complete: true } owner
            || facts.Evidence is not { Sources: not null, Gifts: not null } evidence
            || partition.MerchandisePreparation?.Basis is not { } basis
            || authority.Scope != projection.Scope || authority.CartId != projection.CartId
            || authority.CartVersion != projection.CartVersion || authority.EvaluatedAt != projection.EvaluatedAt
            || owner.EvaluatedAt != projection.EvaluatedAt || owner.Proofs is null
            || set.Candidates.Count != partition.Candidates.Count || evidence.Sources.Count != set.Candidates.Count
            || evidence.Basis?.StableMaterialFingerprint != basis.StableMaterialFingerprint) return null;
        budget.ChargeWork((long)batch.Candidates.Count + partition.Candidates.Count + partition.NegativeRevisionIds.Count
            + set.Candidates.Count + evidence.Sources.Count + evidence.Gifts.Count);
        budget.ChargePayload(256L * (partition.Candidates.Count + partition.NegativeRevisionIds.Count));
        budget.ChargeWork(owner.Proofs.Count);
        var partitionProofs = owner.Proofs.Where(p => p.Kind == CampaignAcceptedProofKind.Partition
            && p.Key == projection.CartId.ToString("N")).Take(2).ToArray();
        if (partitionProofs.Length != 1 || partitionProofs[0].Version != partitionVersion) return null;
        var actual = new Dictionary<CampaignCompositionCandidateId, CampaignRewardCandidatePreparation>();
        foreach (var row in batch.Candidates)
        {
            token.ThrowIfCancellationRequested();
            if (row.Eligibility.Currency != partition.Currency || row.Eligibility.Eligible != true) continue;
            if (!actual.TryAdd(new(row.Eligibility.CampaignId, row.Eligibility.RevisionId), row)) return null;
        }
        var seeds = new Dictionary<CampaignCompositionCandidateId, CampaignCompositionCandidateSeed>();
        foreach (var seed in partition.Candidates)
            if (!seeds.TryAdd(seed.Id, seed)) return null;
        if (actual.Count != seeds.Count) return null;
        var oldSources = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign>();
        foreach (var source in evidence.Sources)
            if (source is null || !oldSources.TryAdd(source.Candidate.Id, source)) return null;
        var sources = new List<CampaignSelectedMerchandiseCampaign>(seeds.Count);
        var seen = new HashSet<CampaignCompositionCandidateId>();
        foreach (var candidate in set.Candidates)
        {
            token.ThrowIfCancellationRequested();
            if (candidate is null || !seen.Add(candidate.Id) || !seeds.TryGetValue(candidate.Id, out var seed)
                || !actual.TryGetValue(candidate.Id, out var row) || row.Terms is not { } terms
                || !oldSources.TryGetValue(candidate.Id, out var previous) || previous.Candidate != candidate
                || candidate.TermsFingerprint != seed.Header.TermsFingerprint || row.PayloadHash != seed.PayloadHash
                || previous.PayloadHash != seed.PayloadHash || candidate.SellerPartyId != seed.Header.SellerPartyId
                || candidate.CombinableWithCampaigns != seed.Header.CombinableWithCampaigns
                || !Same(candidate.BenefitIds, seed.BenefitIds, budget)
                || !Same(candidate.MatchedLineIds, seed.MatchedLineIds, budget)
                || !Same(candidate.AuthorizedPaidSellers, seed.AuthorizedPaidSellers, budget)
                || candidate.RequiredGates is null) return null;
            budget.ChargeWork((long)candidate.RequiredGates.Count + seed.RequiredGates.Count);
            if (!candidate.RequiredGates.ToHashSet(StringComparer.Ordinal).IsSupersetOf(seed.RequiredGates)) return null;
            sources.Add(new(candidate, terms, seed.PriceProofs?.Unit
                ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>(), seed.PriceProofs?.EconomicBundle,
                seed.PayloadHash, batch.VerifiedCoupon));
        }
        var gifts = new List<CampaignSelectedGiftOwnerEvidence>(evidence.Gifts.Count);
        seen.Clear();
        foreach (var gift in evidence.Gifts)
        {
            token.ThrowIfCancellationRequested();
            if (gift is null || !seen.Add(gift.Id) || !seeds.TryGetValue(gift.Id, out var seed)
                || seed.GiftProofs is not { } proof || gift.TermsFingerprint != proof.TermsFingerprint
                || gift.PayloadHash != proof.PayloadHash || gift.SalesChannel != proof.SalesChannel) return null;
            gifts.Add(gift with { Facts = proof.Facts, Choices = proof.Choices });
        }
        return facts with { Evidence = evidence with { Basis = basis, Sources = sources.AsReadOnly(), Gifts = gifts.AsReadOnly() } };
    }

    // Stable digest of the COMPLETE positive and negative S12 decision partition, not
    // an invocation ID or clock. The owner must explicitly bind this exact version.
    internal static string? CaptureVersion(CampaignRewardBatchPreparation batch,
        CampaignCompositionBatchProjection projection, CampaignCompositionPartitionInput partition,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        if (projection.Scope is not { } scope || partition.MerchandisePreparation?.Basis is not { } basis)
            return null;
        using var writer = new CampaignCanonicalWriter("accepted-s13-partition-v1", budget, token);
        writer.Scope(scope); writer.Id(projection.CartId); writer.Number(projection.CartVersion);
        writer.Text(partition.Currency); writer.Number(partition.CurrencyScale); writer.Text(basis.StableMaterialFingerprint);
        budget.ChargeWork((long)batch.Candidates.Count + partition.Candidates.Count + partition.NegativeRevisionIds.Count);
        var rows = batch.Candidates.Where(x => x.Eligibility.Currency == partition.Currency).ToArray();
        if (rows.Length != partition.Candidates.Count + partition.NegativeRevisionIds.Count) return null;
        var positives = new HashSet<Guid>(partition.Candidates.Select(x => x.Id.RevisionId));
        var negatives = partition.NegativeRevisionIds.ToHashSet();
        if (positives.Count != partition.Candidates.Count || negatives.Count != partition.NegativeRevisionIds.Count
            || positives.Overlaps(negatives)) return null;
        foreach (var row in writer.SortedUnique(rows, x => x.Eligibility.RevisionId, Comparer<Guid>.Default))
        {
            token.ThrowIfCancellationRequested();
            var d = row.Eligibility;
            if (d.Eligible is not bool eligible || !(eligible ? positives : negatives).Remove(d.RevisionId)) return null;
            writer.Id(d.CampaignId); writer.Id(d.RevisionId); writer.Flag(eligible);
            writer.Number(d.CampaignRevision); writer.Id(d.PromotionId); writer.Id(d.VersionId);
            writer.Number(d.RuleVersion); writer.Text(d.TermsFingerprint); writer.Text(d.Reason);
            writer.Text(row.PayloadHash);
            var sources = d.SourceVersions;
            writer.ChargeRows(sources.Count, 0);
            foreach (var source in writer.SortedUnique(sources,
                x => (x.NodeId, x.Authority, x.Reference, x.Version),
                Comparer<(Guid Node, string Authority, string Reference, string? Version)>.Create((a, b) =>
                {
                    var compare = a.Node.CompareTo(b.Node);
                    if (compare != 0) return compare;
                    compare = StringComparer.Ordinal.Compare(a.Authority, b.Authority);
                    if (compare != 0) return compare;
                    compare = StringComparer.Ordinal.Compare(a.Reference, b.Reference);
                    return compare != 0 ? compare : StringComparer.Ordinal.Compare(a.Version, b.Version);
                })))
            {
                writer.Id(source.NodeId); writer.Text(source.Authority);
                writer.Text(source.Reference); writer.Text(source.Version);
            }
        }
        return positives.Count == 0 && negatives.Count == 0 ? writer.Complete() : null;
    }

    private static bool Same(IReadOnlyList<Guid>? left, IReadOnlyList<Guid> right, CampaignRewardWorkBudget budget)
    {
        if (left is null || left.Count != right.Count) return false;
        budget.ChargeWork((long)left.Count + right.Count);
        var set = left.ToHashSet();
        return set.Count == left.Count && set.SetEquals(right);
    }
}
