using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Internal stage only. The upstream owner adapters supply authorized lines and buyer
// identity per revision. This is deliberately not a checkout or HTTP contract.
internal sealed record EligibilityInput(Guid RevisionId, string TermsFingerprint, string Channel,
    EligibilityFacts Facts, Guid? CustomerUserId);

internal sealed record EligibilityDecision(Guid RevisionId, Guid? PromotionId, Guid? VersionId,
    string TermsFingerprint, bool? Eligible, string Reason, IReadOnlyList<Guid> Lines);

internal sealed class CampaignEligibilitySnapshotReader(
    PromotionDbContext db, ICurrentCommerceContext commerce, IClock clock, IAudienceMembershipBatch membership)
{
    internal async Task<IReadOnlyList<EligibilityDecision>> ReadBatchAsync(
        IReadOnlyList<EligibilityInput> batch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (batch.Count == 0) return [];
        var context = commerce.Current;
        if (context is null || string.IsNullOrWhiteSpace(context.Edition.DeploymentId)
            || string.IsNullOrWhiteSpace(context.DatabaseConnectionReference.Value)
            || !ValidOwner(context))
            throw new InvalidOperationException("Eligibility requires a resolved store context.");

        var ids = batch.Select(x => x.RevisionId).Distinct().ToArray();
        if (ids.Length != batch.Count || ids.Contains(Guid.Empty)
            || batch.Any(x => x.Facts.Market != batch[0].Facts.Market || x.Channel != batch[0].Channel
                || x.Facts.Currency != batch[0].Facts.Currency || x.CustomerUserId != batch[0].CustomerUserId))
            throw new ArgumentException("One eligibility batch requires a single buyer and commerce scope.", nameof(batch));

        var now = clock.UtcNow;
        var market = batch[0].Facts.Market;
        var currency = batch[0].Facts.Currency;
        var sellers = batch.SelectMany(x => x.Facts.Purchases).Select(x => x.SellerId).Distinct().ToArray();
        var marketplace = context.Edition.Edition == ToobaEdition.Marketplace;

        IQueryable<CampaignContractRevision> Active(DateTimeOffset instant) =>
            db.Set<CampaignContractRevision>().AsNoTracking().Where(r => ids.Contains(r.RevisionId)
                && r.Lifecycle == CampaignContractLifecycles.Active && r.EffectiveFrom <= instant
                && (r.EffectiveTo == null || instant < r.EffectiveTo) && r.Currency == currency
                && (r.Market == null || r.Market == market)
                && (r.SellerPartyId == null || sellers.Contains(r.SellerPartyId.Value)));

        var revisions = await Active(now).ToDictionaryAsync(x => x.RevisionId, token);
        if (revisions.Count == 0) return [];
        var activeIds = revisions.Keys.ToArray();
        var headers = await db.Set<EligibilityHeader>().AsNoTracking()
            .Where(x => activeIds.Contains(x.RevisionId)).ToDictionaryAsync(x => x.RevisionId, token);
        var rules = await db.Set<EligibilityRule>().AsNoTracking().Where(x => activeIds.Contains(x.RevisionId))
            .OrderBy(x => x.PromotionId).ToArrayAsync(token);
        var grouped = rules.ToLookup(x => x.RevisionId);
        var keys = new HashSet<Guid>();
        foreach (var input in batch)
        {
            foreach (var line in input.Facts.Purchases)
            {
                keys.Add(line.OfferId);
                keys.Add(line.VariantId);
                keys.Add(line.ProductId);
                keys.Add(line.SellerId);
                if (line.BrandId.HasValue) keys.Add(line.BrandId.Value);
                if (line.Categories is not null) keys.UnionWith(line.Categories);
                if (line.CategoriesWithAncestors is not null) keys.UnionWith(line.CategoriesWithAncestors);
            }
        }
        var references = keys.ToArray();
        var buyer = batch[0].CustomerUserId;
        var members = await db.Set<EligibilityMember>().AsNoTracking()
            .Where(x => activeIds.Contains(x.RevisionId) &&
                ((x.Kind == "condition" && references.Contains(x.ReferenceId))
                || (x.Kind == "customer" && x.ReferenceId == buyer))).ToArrayAsync(token);
        var matches = members.ToLookup(x => (x.RevisionId, x.Kind, x.SelectionSetId), x => x.ReferenceId);

        async Task<HashSet<(Guid Revision, Guid Seller)>> Consents()
        {
            if (!marketplace || revisions.Values.All(x => x.SellerPartyId.HasValue)) return [];
            var rows = await (from r in Active(now)
                              join c in db.Set<CommercialCampaign>().AsNoTracking() on r.CampaignId equals c.CampaignId
                              join p in db.Set<CampaignParticipationRequest>().AsNoTracking() on r.CampaignId equals p.CampaignId
                              where r.SellerPartyId == null && c.SellerPartyId == null
                                  && c.ConfirmedRevision == r.RevisionNumber && c.ParticipationFingerprint == r.TermsFingerprint
                                  && p.CampaignRevision == r.RevisionNumber && p.TermsFingerprint == r.TermsFingerprint
                                  && sellers.Contains(p.SellerPartyId) && p.Status == CampaignParticipationStatuses.Accepted
                              select new { r.RevisionId, p.SellerPartyId, p.Roles }).ToArrayAsync(token);
            return rows.Where(x => x.Roles.Split(',').Contains(PromotionParticipationRoles.Selling))
                .Select(x => (x.RevisionId, x.SellerPartyId)).ToHashSet();
        }

        var requests = new Dictionary<Guid, IReadOnlyDictionary<Guid, AudienceProbe>?>();
        foreach (var revision in revisions.Values)
        {
            if (!headers.TryGetValue(revision.RevisionId, out var header)) continue;
            var scope = new AudienceScope(context.Tenant?.TenantId.Value, market,
                marketplace ? revision.SellerPartyId : null);
            requests[revision.RevisionId] = FrozenAudience.Requested(header, scope, revision.Market is not null);
        }
        var probes = requests.Values.OfType<IReadOnlyDictionary<Guid, AudienceProbe>>()
            .SelectMany(x => x.Values).Distinct().ToArray();
        IReadOnlyDictionary<AudienceProbe, bool?> answers = new Dictionary<AudienceProbe, bool?>();
        if (probes.Length > 0 && buyer is Guid user && user != Guid.Empty)
        {
            try { answers = await membership.ProbeBatchAsync(probes, user, token); }
            catch (ContractOperationException) { /* No proof for typed leaves. */ }
            catch (TimeoutException) { /* Unrelated campaigns remain evaluable. */ }
        }
        var consent = await Consents();
        var output = new List<EligibilityDecision>();
        foreach (var input in batch.OrderBy(x => x.RevisionId))
        {
            token.ThrowIfCancellationRequested();
            var id = input.RevisionId;
            if (!revisions.TryGetValue(id, out var revision)) continue;
            var fingerprint = revision.TermsFingerprint;
            if (!headers.TryGetValue(id, out var header) || header.TermsFingerprint != fingerprint
                || fingerprint != input.TermsFingerprint || header.RuleCount == 0 || grouped[id].Count() != header.RuleCount)
            {
                output.Add(new(id, null, null, fingerprint, null, "RECONFIRM_REQUIRED", []));
                continue;
            }
            var audience = await FrozenAudience.MatchAsync(revision.CampaignId, header, input,
                requests.GetValueOrDefault(id), answers, matches);
            var lines = input.Facts.Purchases.Where(x => revision.SellerPartyId is { } seller
                ? seller == x.SellerId : !marketplace || consent.Contains((id, x.SellerId))).ToArray();
            foreach (var rule in grouped[id])
            {
                EligibilityDecision Result(bool? value, string reason, IReadOnlyList<Guid>? hits = null) =>
                    new(id, rule.PromotionId, rule.PromotionVersionId, fingerprint, value, reason, hits ?? []);
                if (audience != true || lines.Length == 0)
                {
                    output.Add(Result(audience == true ? false : audience, audience == true ? "SELLER" : "AUDIENCE"));
                    continue;
                }
                var frozen = EligibilityRuleDecoder.Decode(rule);
                if (frozen is null || frozen.SellerPartyId != revision.SellerPartyId
                    || (frozen.Market != null && frozen.Market != market)
                    || (frozen.Currency != null && frozen.Currency != currency)
                    || (frozen.SalesChannel != null && frozen.SalesChannel != input.Channel)
                    || now < frozen.EffectiveFrom || now >= frozen.EffectiveTo)
                {
                    output.Add(Result(null, "RULE_SCOPE"));
                    continue;
                }
                var conditionMembers = frozen.Sets.ToDictionary(x => x.NodeId,
                    x => (IReadOnlySet<Guid>)matches[(id, "condition", x.SelectionSetId)].ToHashSet());
                var facts = input.Facts with { Purchases = lines, Members = conditionMembers, Minimums = frozen.Minimums };
                var match = CampaignConditionEvaluator.Evaluate(rule.PromotionVersionId, frozen.Nodes, facts);
                output.Add(Result(match.Eligible, match.Eligible switch
                {
                    true => "MATCH", false => "CONDITIONS", null => "UNKNOWN"
                }, match.LineIds));
            }
        }

        if (!ReferenceEquals(context, commerce.Current))
            throw new InvalidOperationException("Commerce context changed during eligibility evaluation.");
        var latest = await Active(clock.UtcNow).ToDictionaryAsync(x => x.RevisionId, x => x.TermsFingerprint, token);
        var refreshed = await Consents();
        var changed = consent.Except(refreshed).Concat(refreshed.Except(consent)).Select(x => x.Revision).ToHashSet();
        return output.Select(x => latest.GetValueOrDefault(x.RevisionId) != x.TermsFingerprint || changed.Contains(x.RevisionId)
            ? x with { Eligible = null, Lines = Array.Empty<Guid>(), Reason = "STALE_REVISION" } : x).ToArray();
    }

    private static bool ValidOwner(CommerceContext context) => context.Edition.Edition switch
    {
        ToobaEdition.Marketplace => context.Tenant is null,
        ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } t
            && !string.IsNullOrWhiteSpace(t.TenantId.Value) && t.ConnectionReference == context.DatabaseConnectionReference,
        _ => false
    };
}
