using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Final pure acceptance and reserve-read fence. The only entry calculates the real complete
/// selected search. No public preview/caller receipt, substitution, persistence or financial activation.</summary>
internal static partial class CampaignAcceptedPlanPolicy
{
    internal static CampaignAcceptedPlanResult Evaluate(CampaignCompositionCandidateSet? set,
        CampaignCompositionAuthorityFacts? authority, CampaignCompositionCapacitySnapshot? capacity,
        CampaignCompositionPolicySnapshot? policy, CampaignSelectedCompositionEvidence? evidence,
        CampaignAcceptedOwnerEvidence? owner, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (set is not { Complete: true, Candidates: not null } || authority is not { Complete: true }
            || capacity is null || policy is null || evidence is null || owner is not { Complete: true, Header: not null }
            || owner.Header.Scope != authority.Scope || owner.Header.CartId != authority.CartId
            || owner.Header.CartVersion != authority.CartVersion || owner.Header.Currency != authority.Currency.Code
            || owner.Header.CurrencyScale != authority.Currency.Scale || owner.Header.Policy != policy.Identity
            || owner.InvocationBaselineFingerprint != authority.BaselineFingerprint || owner.EvaluatedAt != authority.EvaluatedAt
            || owner.Header.AcceptedFrom > authority.EvaluatedAt || owner.Header.AcceptedUntil <= authority.EvaluatedAt)
            return new(CampaignAcceptedPlanStatus.IncompleteFacts);
        if (!CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)
            || !CampaignCouponPlanFence.MatchesAcceptance(owner, evidence, authority, policy))
            return new(CampaignAcceptedPlanStatus.PolicyBlocked);
        try
        {
            // Precheck identity, TTL and complete proof stamp windows before DFS. The complete
            // material is written once after the exact successful search, never per alternative.
            using var id = new CampaignCanonicalWriter("tooba.promotion.accepted-plan-id-v2", budget, token);
            CampaignPlanFingerprint.WriteHeader(id, owner.Header);
            var planId = id.Complete();
            using var w = new CampaignCanonicalWriter("tooba.promotion.accepted-plan-v2", budget, token);
            CampaignPlanFingerprint.WriteHeader(w, owner.Header);
            w.Text(planId);
            var proofs = WriteOwnerHeader(w, owner, authority, policy, evidence);
            var selection = CampaignCompositionPolicy.EvaluateSelected(set, authority, capacity, policy, evidence, budget, token);
            if (selection.Result.Status != CampaignCompositionStatus.Evaluated)
                return new(selection.Result.Status switch
                {
                    CampaignCompositionStatus.PolicyBlocked => CampaignAcceptedPlanStatus.PolicyBlocked,
                    CampaignCompositionStatus.NoEligible => CampaignAcceptedPlanStatus.NoEligible,
                    CampaignCompositionStatus.ResourceLimit => CampaignAcceptedPlanStatus.ResourceLimit,
                    _ => CampaignAcceptedPlanStatus.IncompleteFacts
                });
            if (selection.WinnerReceipt is not { HasGrant: true } winner || selection.Result.Winner is not { } chosen
                || winner.InvocationBaselineFingerprint != authority.BaselineFingerprint || winner.Policy != policy.Identity
                || winner.Currency != authority.Currency || owner.Payment.NoPaymentRequired && winner.RemainingDirectPayableMinor != 0
                || winner.CommitmentFingerprint != chosen.CommitmentFingerprint
                || winner.RemainingDirectPayableMinor != chosen.RemainingDirectPayableMinor
                || winner.CandidateIds.Count != 1 || !winner.CandidateIds.SequenceEqual(chosen.CandidateIds))
                return new(CampaignAcceptedPlanStatus.IncompleteFacts);
            var publications = WriteCandidates(w, set, evidence, owner, proofs, token, out var consents);
            WriteSources(w, owner.Header, authority, evidence, proofs, token);
            var buckets = WriteCapacity(w, owner.Header, capacity, evidence.CapacityOwner, proofs, token);
            var reversals = WriteReversals(w, owner, evidence, token);

            RequireReversals(w, winner, reversals, token);
            w.Text(winner.CommitmentFingerprint); w.Text(winner.SelectedEvidenceFingerprint);
            foreach (var candidate in w.SortedUnique(winner.CandidateIds, x => x.RevisionId, Comparer<Guid>.Default))
            { w.Id(candidate.CampaignId); w.Id(candidate.RevisionId); }
            w.Number(winner.RemainingDirectPayableMinor);
            var local = new CampaignAcceptedLocalVersions(owner.Header.Scope, owner.Header.Generation, owner.Header.Policy,
                Array.AsReadOnly(publications), Array.AsReadOnly(buckets), Array.AsReadOnly(consents));
            var claimEvidence = FreezeClaimEvidence(winner, authority, evidence, reversals.Values, budget, token);
            return new(CampaignAcceptedPlanStatus.Prepared,
                new(owner.Header, new(planId, w.Complete()), winner, local, ClaimEvidence: claimEvidence,
                    Coupon: owner.ProtectedCouponReference.HasValue ? evidence.Sources[0].Coupon : null));
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignAcceptedPlanStatus.ResourceLimit);
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignAcceptedPlanStatus.IncompleteFacts);
        }
    }

    /// <summary>Fresh read of the same use case and accepted window; caller uses the durable intent's expected hashes.
    /// On mismatch no replacement receipt or new prices are returned. Technical exhaustion is distinct from stale facts.</summary>
    internal static CampaignAcceptedPlanResult Revalidate(CampaignPlanHeader accepted, CampaignPlanHashes expected,
        CampaignCompositionCandidateSet? set, CampaignCompositionAuthorityFacts? authority,
        CampaignCompositionCapacitySnapshot? capacity, CampaignCompositionPolicySnapshot? policy,
        CampaignSelectedCompositionEvidence? evidence, CampaignAcceptedOwnerEvidence? owner,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (accepted is null || expected is null || owner?.Header != accepted
            || !CampaignCanonicalWriter.IsFingerprint(expected.PlanId)
            || !CampaignCanonicalWriter.IsFingerprint(expected.PlanFingerprint))
            return new(CampaignAcceptedPlanStatus.RepriceRequired);
        var result = Evaluate(set, authority, capacity, policy, evidence, owner, budget, token);
        if (result.Status == CampaignAcceptedPlanStatus.ResourceLimit) return result;
        return result.Receipt is { } receipt && receipt.Hashes == expected
            ? new(CampaignAcceptedPlanStatus.Prepared, receipt with { Revalidated = true })
            : new(CampaignAcceptedPlanStatus.RepriceRequired);
    }

    /// <summary>Inside the future local transaction, after deterministic locks and authoritative DB time.
    /// Read versions/limits and remaining from locked rows, never a second external request.
    /// This pure predicate does not itself acquire locks, reserve stock, or establish owner leases.</summary>
    internal static bool MatchesLockedVersions(CampaignAcceptedPlanReceipt receipt,
        CampaignAcceptedLocalVersions? actual, DateTimeOffset databaseNow,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var expected = receipt.LocalFence;
        if (receipt.Winner.CandidateIds is not { Count: 1 } || actual is null || actual.Scope != expected.Scope || actual.Generation != expected.Generation
            || actual.Policy != expected.Policy || databaseNow < receipt.Header.AcceptedFrom
            || databaseNow >= receipt.Header.AcceptedUntil
            || actual.Publications is null || actual.Buckets is null || actual.Consents is null
            || actual.Publications.Count != expected.Publications.Count || actual.Buckets.Count != expected.Buckets.Count || actual.Consents.Count != expected.Consents.Count)
            return false;
        budget.ChargeWork((long)actual.Publications.Count + actual.Buckets.Count + actual.Consents.Count);
        var publications = new Dictionary<Guid, CampaignAcceptedLocalPublication>();
        foreach (var row in actual.Publications)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || !publications.TryAdd(row.RevisionId, row)) return false;
        }
        var buckets = new Dictionary<string, CampaignAcceptedLocalBucket>(StringComparer.Ordinal);
        foreach (var row in actual.Buckets)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || string.IsNullOrWhiteSpace(row.BucketKey)) return false;
            budget.ChargePayload(4L * row.BucketKey.Length);
            if (!buckets.TryAdd(row.BucketKey, row)) return false;
        }
        var consents = new Dictionary<(Guid, Guid, string), CampaignPlanConsent>();
        foreach (var row in actual.Consents)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || string.IsNullOrWhiteSpace(row.Role)) return false;
            budget.ChargePayload(4L * row.Role.Length);
            if (!consents.TryAdd((row.RevisionId, row.SellerId, row.Role), row)) return false;
        }
        foreach (var row in expected.Consents)
        {
            token.ThrowIfCancellationRequested();
            if (!consents.TryGetValue((row.RevisionId, row.SellerId, row.Role), out var found) || row != found) return false;
        }
        foreach (var row in expected.Publications)
        {
            token.ThrowIfCancellationRequested();
            if (!publications.TryGetValue(row.RevisionId, out var found) || row != found) return false;
        }
        foreach (var row in expected.Buckets)
        {
            token.ThrowIfCancellationRequested();
            if (!buckets.TryGetValue(row.BucketKey, out var found) || row != found) return false;
        }
        return true;
    }
}
