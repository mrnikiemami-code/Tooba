using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// These are server-internal identities supplied by the already-authorized candidate pipeline.
// They contain neither a client principal nor a grant. Include every positive candidate,
// including non-winners. Absence/staleness of any row invalidates the whole read.
internal sealed record CampaignEconomicCandidateIdentity(Guid CampaignId, Guid RevisionId, long CommercialRevision,
    Guid PromotionId, Guid PromotionVersionId, int RuleVersion, Guid? SellerId, string Currency, int CurrencyScale,
    string TermsFingerprint, string PayloadHash, bool Combinable);

internal sealed record CampaignLocalEconomicPublication(CampaignAcceptedLocalPublication Identity,
    CampaignCapacityDefinition Definition, long DefinitionVersion, string DefinitionProofReference,
    string DefinitionHash, string AdmissionEvidenceHash, DateTimeOffset ValidUntil, DateTimeOffset? ValidFrom = null);

internal sealed record CampaignLocalEconomicRead(long Generation, CampaignPolicyScope Scope,
    CampaignPolicyIdentity Policy, IReadOnlyList<CampaignLocalEconomicPublication> Publications,
    IReadOnlyList<CampaignLocalCapacityFact>? Capacity = null);

// Owner-local read only. It is NOT the verifier of external approvals, consent, order,
// inventory or settlement. The current policy must originate from the real policy owner.
// Until those producers exist, this reader is not an admission or a public endpoint.
internal sealed class CampaignEconomicPublicationReader(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, IClock clock)
{
    private const int QueryBatchSize = 500;

    internal Task<CampaignLocalEconomicRead?> ReadAsync(CampaignPolicyScope scope,
        CampaignCompositionPolicySnapshot policy, CampaignPolicyIdentity currentApprovedPolicy,
        IReadOnlyList<CampaignEconomicCandidateIdentity> candidates, CampaignRewardWorkBudget budget,
        CancellationToken token) =>
        ReadCoreAsync(scope, policy, currentApprovedPolicy, candidates, null, budget, token);

    // The capacity requests are semantic keys from the server-owned candidate/owner
    // pipeline; this only proves local DB facts, never buyer, funder or calendar authority.
    internal Task<CampaignLocalEconomicRead?> ReadWithCapacityAsync(CampaignPolicyScope scope,
        CampaignCompositionPolicySnapshot policy, CampaignPolicyIdentity currentApprovedPolicy,
        IReadOnlyList<CampaignEconomicCandidateIdentity> candidates,
        IReadOnlyList<CampaignLocalCapacityRequest> capacityRequests, CampaignRewardWorkBudget budget,
        CancellationToken token) =>
        capacityRequests is null ? Task.FromResult<CampaignLocalEconomicRead?>(null)
            : ReadCoreAsync(scope, policy, currentApprovedPolicy, candidates, capacityRequests, budget, token);

    private async Task<CampaignLocalEconomicRead?> ReadCoreAsync(CampaignPolicyScope scope,
        CampaignCompositionPolicySnapshot policy, CampaignPolicyIdentity currentApprovedPolicy,
        IReadOnlyList<CampaignEconomicCandidateIdentity> candidates, IReadOnlyList<CampaignLocalCapacityRequest>? capacityRequests,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = storeCommerce.Current;
        var now = Canonical(clock.UtcNow);
        if (System.Transactions.Transaction.Current is not null
            || scope is null || policy is null || candidates is null || budget is null
            || !CampaignEconomicScopeAuthority.Matches(scope, context, store)
            || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)
            || !policy.IsCurrent(currentApprovedPolicy, scope, now)
            || !db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null)
            return null;
        budget.ChargeWork(candidates.Count);
        var requested = new Dictionary<Guid, CampaignEconomicCandidateIdentity>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            // M1 cannot currently admit Marketplace platform participation campaigns.
            // Do not infer consent from an active commercial revision.
            if (!ValidIdentity(candidate, scope.Edition == ToobaEdition.Marketplace)
                || !requested.TryAdd(candidate.RevisionId, candidate)) return null;
        }

        var hash = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
        var editionName = scope.Edition.ToString();
        bool SameScope() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        // A missing bucket is evidence only on the primary, in the same snapshot
        // as publication, generation and revocations. No extra query for this check.
        var generation = capacityRequests is null
            ? await db.Set<CampaignEconomicGenerationRow>().AsNoTracking()
                .Where(x => x.Id == 1 && !db.Set<CampaignEconomicPolicyRevocationRow>().Any(r =>
                    r.ScopeFingerprint == hash && r.PolicyVersion == currentApprovedPolicy.Version
                    && r.PolicyFingerprint == currentApprovedPolicy.Fingerprint))
                .Select(x => x.Version).SingleOrDefaultAsync(token)
            : await db.Database.SqlQuery<long>($"""
                SELECT version AS "Value" FROM promotion.promotion_generation
                WHERE id = 1 AND NOT pg_is_in_recovery()
                  AND NOT EXISTS (SELECT 1 FROM promotion.campaign_economic_policy_revocations r
                    WHERE r.scope_fingerprint = {hash} AND r.policy_version = {currentApprovedPolicy.Version}
                      AND r.policy_fingerprint = {currentApprovedPolicy.Fingerprint})
                """).SingleOrDefaultAsync(token);
        if (generation <= 0 || !SameScope()) return null;

        var result = new List<CampaignLocalEconomicPublication>(requested.Count);
        foreach (var chunk in requested.Values.Chunk(QueryBatchSize))
        {
            token.ThrowIfCancellationRequested();
            if (!SameScope()) return null;
            var ids = chunk.Select(c => c.RevisionId).ToArray();
            var currencies = chunk.Select(c => c.Currency).Distinct().ToArray();
            var sellers = chunk.Where(c => c.SellerId.HasValue).Select(c => c.SellerId!.Value).Distinct().ToArray();
            var active = CampaignEligibilitySnapshotReader.ActiveScope(db, now, scope.Market, currencies, sellers,
                scope.Edition == ToobaEdition.Marketplace);
            var query = from p in db.Set<CampaignEconomicPublicationRow>().AsNoTracking()
                        join state in db.Set<CampaignEconomicStateRow>().AsNoTracking()
                            on p.CampaignId equals state.CampaignId
                        join proof in db.Set<CampaignEconomicAdmissionProofRow>().AsNoTracking()
                            on new { state.CampaignId, state.Epoch } equals new { proof.CampaignId, proof.Epoch }
                        join r in active on p.RevisionId equals r.RevisionId
                        join campaign in db.Set<CommercialCampaign>().AsNoTracking()
                            on p.CampaignId equals campaign.CampaignId
                        join definition in db.Set<CampaignCapacityDefinitionRow>().AsNoTracking()
                            on p.CampaignId equals definition.CampaignId
                        join header in db.Set<EligibilityHeader>().AsNoTracking() on p.RevisionId equals header.RevisionId
                        join rule in db.Set<EligibilityRule>().AsNoTracking() on p.RevisionId equals rule.RevisionId
                        join reward in db.Set<CampaignRewardSnapshot>().AsNoTracking() on p.RevisionId equals reward.RevisionId
                        where ids.Contains(p.RevisionId) && p.ScopeFingerprint == hash
                            && p.DeploymentId == scope.DeploymentId && p.Edition == editionName
                            && p.TenantId == scope.TenantId && p.StoreId == scope.StoreId && p.Market == scope.Market
                            && p.PolicyVersion == policy.Version && p.PolicyFingerprint == policy.Fingerprint
                            && state.CurrentRevisionId == p.RevisionId && state.AdmissionOpen
                            && state.AdmissionValidUntil > now && state.CommercialRevision == campaign.Revision
                            && proof.RevisionId == p.RevisionId && proof.CommercialRevision == state.CommercialRevision
                            && proof.EvidenceHash == state.AdmissionEvidenceHash && proof.ValidUntil == state.AdmissionValidUntil
                            && r.CampaignId == p.CampaignId && r.Market == scope.Market
                            && r.TermsFingerprint == p.TermsFingerprint && r.Currency == p.Currency
                            && r.CombinableWithCampaigns == p.Combinable
                            && header.TermsFingerprint == p.TermsFingerprint && header.RuleCount == 1
                            && rule.PromotionId == p.PromotionId && rule.PromotionVersionId == p.PromotionVersionId
                            && rule.VersionNumber == p.RuleVersion
                            && reward.CampaignId == p.CampaignId && reward.TermsFingerprint == p.TermsFingerprint
                            && reward.PayloadHash == p.PayloadHash && reward.Format == CampaignRewardSnapshotCodec.Format
                            && reward.Algorithm == CampaignRewardSnapshotCodec.Algorithm
                            && definition.DefinitionHash == p.CapacityDefinitionHash
                            && definition.Currency == p.Currency && definition.CurrencyScale == p.CurrencyScale
                        select new { Publication = p, State = state, Definition = definition, r.SellerPartyId };
            // A sentinel detects ambiguous rows without unbounded materialization.
            var rows = await query.Take(chunk.Length + 1).ToArrayAsync(token);
            if (!SameScope() || rows.Length != chunk.Length) return null;
            budget.ChargeWork(rows.Length);
            var found = new HashSet<Guid>();
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                var p = row.Publication;
                var state = row.State;
                var d = row.Definition;
                if (!found.Add(p.RevisionId) || !requested.TryGetValue(p.RevisionId, out var identity)
                    || !CampaignEconomicScopeAuthority.MatchesStoredScope(p, scope)
                    || !Matches(identity, p, state, row.SellerPartyId, now)
                    || d.DefinitionVersion <= 0 || string.IsNullOrWhiteSpace(d.ProofReference)
                    || !CampaignCanonicalWriter.IsFingerprint(d.DefinitionHash)) return null;
                budget.ChargePayload(4L * d.ProofReference.Length);
                var definition = new CampaignCapacityDefinition(d.CampaignId, d.Currency, d.CurrencyScale,
                    d.CustomerPeriod, (CampaignCapacityCalendar)d.Calendar, d.ZoneId, d.ZoneRulesVersion,
                    (DayOfWeek?)d.WeekStart, d.CampaignStart);
                if (!CampaignCapacityWindowPolicy.ValidDefinition(definition)
                    || CampaignEconomicPublicationPolicy.DefinitionHash(definition, budget, token) != d.DefinitionHash)
                    return null;
                result.Add(new(new(p.CampaignId, p.RevisionId, state.CommercialRevision, p.TermsFingerprint,
                    p.PayloadHash, p.PublicationVersion, state.Epoch), definition, d.DefinitionVersion,
                    d.ProofReference, d.DefinitionHash, state.AdmissionEvidenceHash!, state.AdmissionValidUntil!.Value,
                    state.UpdatedAt > p.PublishedAt ? state.UpdatedAt : p.PublishedAt));
            }
            if (found.Count != chunk.Length) return null;
        }
        IReadOnlyList<CampaignLocalCapacityFact>? capacity = null;
        if (capacityRequests is not null)
        {
            capacity = await CampaignLocalCapacityReader.ReadAsync(db, scope, policy, result, capacityRequests,
                now, budget, SameScope, token);
            if (capacity is null || !SameScope()) return null;
        }
        // No result may survive an expired admission or policy while reading a batch.
        var finished = Canonical(clock.UtcNow);
        if (!SameScope() || !policy.IsCurrent(currentApprovedPolicy, scope, finished)
            || result.Any(r => r.ValidUntil <= finished)
            || capacity is not null && capacity.Any(r => r.ValidUntil <= finished)) return null;
        await tx.CommitAsync(token);
        if (!SameScope()) return null;
        return new(generation, scope, currentApprovedPolicy, result.OrderBy(r => r.Identity.RevisionId).ToArray(), capacity);
    }

    internal static bool ValidIdentity(CampaignEconomicCandidateIdentity? c, bool marketplace) =>
        c is not null && c.CampaignId != Guid.Empty && c.RevisionId != Guid.Empty && c.CommercialRevision > 0
        && c.PromotionId != Guid.Empty && c.PromotionVersionId != Guid.Empty && c.RuleVersion > 0
        && c.SellerId != Guid.Empty && (!marketplace || c.SellerId.HasValue)
        && c.Currency is { Length: 3 } && c.Currency.All(ch => ch is >= 'A' and <= 'Z')
        && c.CurrencyScale is >= 0 and <= 4 && CampaignCanonicalWriter.IsFingerprint(c.TermsFingerprint)
        && CampaignCanonicalWriter.IsFingerprint(c.PayloadHash);

    internal static bool Matches(CampaignEconomicCandidateIdentity c, CampaignEconomicPublicationRow p,
        CampaignEconomicStateRow state, Guid? seller, DateTimeOffset now) =>
        p.CampaignId == c.CampaignId && p.RevisionId == c.RevisionId
        && state.CampaignId == c.CampaignId && state.CurrentRevisionId == c.RevisionId
        && state.CommercialRevision == c.CommercialRevision && state.AdmissionOpen && state.Epoch > 0
        && state.AdmissionValidUntil is { } until && until > now && state.UpdatedAt <= now
        && CampaignCanonicalWriter.IsFingerprint(state.AdmissionEvidenceHash)
        && p.PublicationVersion > 0 && p.PublishedAt <= now
        && p.PromotionId == c.PromotionId && p.PromotionVersionId == c.PromotionVersionId
        && p.RuleVersion == c.RuleVersion && seller == c.SellerId
        && p.Currency == c.Currency && p.CurrencyScale == c.CurrencyScale && p.Combinable == c.Combinable
        && p.TermsFingerprint == c.TermsFingerprint && p.PayloadHash == c.PayloadHash;

    private static DateTimeOffset Canonical(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
}
