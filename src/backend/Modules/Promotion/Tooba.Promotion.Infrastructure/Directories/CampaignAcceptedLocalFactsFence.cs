using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Checks only the actual owner-local publication and capacity facts. External owner
/// evidence remains mandatory; neither an admitted publication nor a missing row grants a cap.</summary>
internal static class CampaignAcceptedLocalFactsFence
{
    internal static async Task<bool> VerifyAsync(PromotionDbContext db, ICurrentCommerceContext commerce,
        ICurrentStoreCommerceContext store, IClock clock, CampaignAcceptedPlanFacts facts,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (facts?.Owner?.Header is not { } header) return false;
        return await VerifyAsync(db, commerce, store, clock, CampaignEconomicReadWindow.FromAccepted(header),
            new(facts.Candidates, facts.Authority, facts.Capacity, facts.Policy, facts.Evidence),
            facts.Owner.Publications, facts.Owner.Proofs, budget, token);
    }

    internal static async Task<bool> VerifyAsync(PromotionDbContext db, ICurrentCommerceContext commerce,
        ICurrentStoreCommerceContext store, IClock clock, CampaignEconomicReadWindow window, CampaignOwnerSelectedFacts facts,
        IReadOnlyList<CampaignAcceptedPublication> publications, IReadOnlyList<CampaignAcceptedProof> proofs,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (facts.Policy is null || facts.Authority?.CurrentApprovedPolicy != window.Policy || facts.Policy.Identity != window.Policy
            || facts.Authority.Scope != window.Scope || facts.Authority.CartId != window.CartId || facts.Authority.CartVersion != window.CartVersion
            || facts.Evidence?.Sources is not { } sources || facts.Evidence.CapacityOwner?.Bindings is not { } bindings
            || facts.Candidates?.Candidates is not { } candidates || sources.Count != candidates.Count)
            return false;
        budget.ChargeWork((long)sources.Count + bindings.Count);
        budget.ChargePayload(160L * sources.Count + 128L * bindings.Count);
        var identities = new List<CampaignEconomicCandidateIdentity>(sources.Count);
        var byCandidate = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign>();
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            if (source?.Candidate is not { Id: not null } c || source.Terms is not { } terms
                || source.PayloadHash is not string payload || !byCandidate.TryAdd(c.Id, source)) return false;
            identities.Add(new(c.Id.CampaignId, c.Id.RevisionId, c.CommercialRevision, terms.PromotionId,
                terms.PromotionVersionId, terms.RuleVersion, c.SellerPartyId, c.Currency.Code, c.Currency.Scale,
                c.TermsFingerprint, payload, c.CombinableWithCampaigns));
        }
        var requests = new List<CampaignLocalCapacityRequest>(bindings.Count);
        foreach (var binding in bindings)
        {
            token.ThrowIfCancellationRequested();
            if (binding?.Identity is not { } identity || binding.CandidateId is null
                || !byCandidate.TryGetValue(binding.CandidateId, out var source)
                || source.Candidate.Id.CampaignId != identity.CampaignId
                || binding.CommercialRevision != source.Candidate.CommercialRevision
                || binding.TermsFingerprint != source.Candidate.TermsFingerprint || binding.PayloadHash != source.PayloadHash
                || !CampaignCapacityBucketKey.Matches(identity, binding.BucketKey, binding.Scale)) return false;
            requests.Add(new(binding.CandidateId.RevisionId, identity, binding.Scale, binding.WindowEnd, binding.Calendar));
        }
        var local = await new CampaignEconomicPublicationReader(db, commerce, store, clock)
            .ReadWithCapacityAsync(window.Scope, facts.Policy, window.Policy, identities, requests, budget, token);
        return Matches(window, facts, publications, proofs, local, budget, token);
    }

    internal static bool Matches(CampaignAcceptedPlanFacts facts, CampaignLocalEconomicRead? local,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return facts?.Owner?.Header is { } header && Matches(CampaignEconomicReadWindow.FromAccepted(header),
            new(facts.Candidates, facts.Authority, facts.Capacity, facts.Policy, facts.Evidence),
            facts.Owner.Publications, facts.Owner.Proofs, local, budget, token);
    }

    internal static bool Matches(CampaignEconomicReadWindow window, CampaignOwnerSelectedFacts facts,
        IReadOnlyList<CampaignAcceptedPublication> publications, IReadOnlyList<CampaignAcceptedProof> proofs,
        CampaignLocalEconomicRead? local, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (local is null || local.Scope != window.Scope || local.Policy != window.Policy || local.Generation != window.Generation
            || publications is null || local.Publications.Count != publications.Count
            || facts.Evidence?.CapacityOwner?.Bindings is not { } bindings || local.Capacity is not { } capacity
            || bindings.Count != capacity.Count || proofs is null
            || facts.Capacity?.Entries is not { } entries) return false;

        budget.ChargeWork((long)publications.Count + bindings.Count + proofs.Count + entries.Count);
        var publicationByRevision = new Dictionary<Guid, CampaignLocalEconomicPublication>();
        foreach (var p in local.Publications)
            if (!publicationByRevision.TryAdd(p.Identity.RevisionId, p)) return false;
        foreach (var p in publications)
        {
            token.ThrowIfCancellationRequested();
            if (p?.Revision is not { } r || !publicationByRevision.Remove(r.RevisionId, out var current)
                || current.Identity != new CampaignAcceptedLocalPublication(r.CampaignId, r.RevisionId,
                    r.CommercialRevision, r.TermsFingerprint, r.PayloadHash, r.PublicationVersion, r.Epoch)
                || !p.Complete || !p.Active || r.Selected || p.Reference != current.AdmissionEvidenceHash
                || current.ValidFrom is not DateTimeOffset started || p.ValidFrom < started
                || p.ValidUntil is not DateTimeOffset until || until > current.ValidUntil
                || p.ValidFrom > window.ValidFrom || until < window.ValidUntil) return false;
        }
        var byBucket = new Dictionary<string, CampaignLocalCapacityFact>(StringComparer.Ordinal);
        foreach (var fact in capacity)
            if (!byBucket.TryAdd(fact.BucketKey, fact)) return false;
        var localProofs = new Dictionary<(CampaignAcceptedProofKind, string), CampaignAcceptedProof>();
        foreach (var proof in proofs)
        {
            token.ThrowIfCancellationRequested();
            if (proof is null || string.IsNullOrWhiteSpace(proof.Key)) return false;
            if (proof.Kind is CampaignAcceptedProofKind.Capacity or CampaignAcceptedProofKind.CapacityInitialization
                && proof.Key.StartsWith("claim:", StringComparison.Ordinal)
                && !localProofs.TryAdd((proof.Kind, proof.Key), proof)) return false;
        }
        var claimEntries = new Dictionary<string, CampaignCompositionCapacityEntry>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry?.Key is not { } key) return false;
            if (key.Kind == CampaignCompositionCapacityKind.ClaimBucket
                && (key.BucketKey is not string bucket || !claimEntries.TryAdd(bucket, entry))) return false;
        }
        foreach (var binding in bindings)
        {
            token.ThrowIfCancellationRequested();
            if (binding is null || !byBucket.Remove(binding.BucketKey, out var fact)
                || fact.Request.RevisionId != binding.CandidateId.RevisionId || fact.Request.Identity != binding.Identity
                || fact.Request.Scale != binding.Scale || fact.Request.WindowEnd != binding.WindowEnd
                || fact.Request.Calendar != binding.Calendar || fact.ValidUntil < window.ValidUntil)
                return false;
            if (fact.Balance is { } observed && (observed.BucketKey != binding.BucketKey
                || observed.Identity != binding.Identity || observed.Scale != binding.Scale
                || !CampaignClaimLifecycle.TryAvailable(observed, out var actualAvailable)
                || actualAvailable != fact.AvailableUnits)) return false;
            string key = "claim:" + binding.BucketKey;
            CampaignAcceptedProof? stamp;
            long? available;
            if (binding.Initialization is { } init)
            {
                // Same proof for absent and pristine v1 rows, never for a previously-used row.
                // The cap comes from owner-approved terms/binding, not from absence.
                if (fact.Initialization != init || fact.InitializationStamp is not { } initStamp
                    || !localProofs.Remove((CampaignAcceptedProofKind.CapacityInitialization, key), out var presented)
                    || presented != initStamp || binding.OwnerVersion != 1
                    || fact.Balance is { } existing && (existing.Version != 1 || existing.Reserved != 0
                        || existing.Consumed != 0 || existing.LimitMode != binding.LimitMode
                        || existing.EffectiveLimitUnits != binding.EffectiveLimitUnits)) return false;
                stamp = initStamp with { Kind = CampaignAcceptedProofKind.Capacity, Version = "1" };
                available = binding.EffectiveLimitUnits; // domain checks independently approved cap/mode
                if (fact.Balance is not null && fact.AvailableUnits != available) return false;
            }
            else
            {
                if (fact.Balance is not { } balance || fact.BalanceProof is not { } balanceStamp
                    || balance.Version != binding.OwnerVersion || balance.LimitMode != binding.LimitMode
                    || balance.EffectiveLimitUnits != binding.EffectiveLimitUnits) return false;
                stamp = balanceStamp;
                available = fact.AvailableUnits;
            }
            if (stamp.Reference != binding.ProofReference || stamp.Version != binding.OwnerVersion.ToString(CultureInfo.InvariantCulture)
                || stamp.ValidFrom > window.ValidFrom || stamp.ValidUntil < window.ValidUntil
                || !localProofs.Remove((CampaignAcceptedProofKind.Capacity, key), out var provided) || provided != stamp)
                return false;
            if (binding.LimitMode == "unlimited")
            {
                if (binding.EffectiveLimitUnits.HasValue || available.HasValue || claimEntries.ContainsKey(binding.BucketKey))
                    return false;
            }
            else if (binding.LimitMode != "limited" || binding.EffectiveLimitUnits is not >= 0
                || available is not >= 0 || available > binding.EffectiveLimitUnits
                || !claimEntries.Remove(binding.BucketKey, out var e) || e.OwnerVersion != binding.OwnerVersion
                || e.Scale != binding.Scale || e.ProofReference != stamp.Reference || e.AvailableUnits != available
                || e.BaselineDemand != 0) return false;
        }
        return publicationByRevision.Count == 0 && byBucket.Count == 0 && claimEntries.Count == 0 && localProofs.Count == 0;
    }
}
