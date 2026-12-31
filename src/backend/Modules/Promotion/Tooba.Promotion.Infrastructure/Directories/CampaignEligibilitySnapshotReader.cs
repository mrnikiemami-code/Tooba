using System.Data;
using System.Data.Common;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Internal stage only. The upstream owner adapters supply authorized lines and buyer
// identity per revision. This is deliberately not a checkout or HTTP contract.
internal sealed record EligibilityInput(Guid RevisionId, string TermsFingerprint, string Channel,
    EligibilityFacts Facts, Guid? CustomerUserId, Guid ContextId = default, bool Discovered = false,
    Guid? CartId = null, int? CartVersion = null, EligibilityCartSelection? CartSelection = null);

internal sealed record EligibilityContext(Guid Id, EligibilityFacts Facts, Guid? CartId = null, int? CartVersion = null, EligibilityCartSelection? CartSelection = null);

internal sealed record EligibilityDecision(Guid ContextId, Guid CampaignId, Guid RevisionId, long CampaignRevision,
    Guid? PromotionId, Guid? VersionId, int? RuleVersion, string TermsFingerprint, bool? Eligible,
    string Reason, IReadOnlyList<Guid> Lines, IReadOnlyList<EligibilityPurchase> Purchases,
    IReadOnlyList<EligibilityQuantityMeasure> Quantities, IReadOnlyList<CampaignEligibilitySourceVersion> SourceVersions,
    DateTimeOffset? RuleEffectiveTo = null, Guid? CampaignSellerId = null, int RuleCount = 0);

// A prepared batch is request-local only. Its decisions are not consumable until
// the shared lifecycle/participation fence has verified every currency.
internal sealed record EligibilityPreparedBatch(CommerceContext Context, string Market, string Currency,
    Guid[] Sellers, IReadOnlySet<(Guid Revision, Guid Seller)> Consents, IReadOnlyList<EligibilityDecision> Decisions,
    CampaignCompositionEvidence? Composition = null);

internal sealed record SellingConsentRead(HashSet<(Guid Revision, Guid Seller)> Allowed,
    IReadOnlyList<CampaignCompositionSellingConsent> Evidence)
{
    internal static SellingConsentRead Empty() => new([], []);
}

internal sealed partial class CampaignEligibilitySnapshotReader(
    PromotionDbContext db, ICurrentCommerceContext commerce, IClock clock, IAudienceMembershipBatch membership,
    IEnumerable<IEligibilityContextFactSource>? sources = null, ICacheBatch? cache = null,
    ICacheKeyBuilder? cacheKeys = null, CacheBatchSettings? cacheSettings = null,
    CampaignEligibilityLoadCoordinator? coordinator = null)
{
    private void RequireCurrentScope(CommerceContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(context, EligibilityCommerceScope.Require(commerce)))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.EligibilityCommerceChangedEvaluation);
    }

    // Each context has its own lines, even when several cards share an Offer seller.
    // Discovery and frozen-data loading remain batched across all contexts of one currency.
    internal Task<IReadOnlyList<EligibilityDecision>> DiscoverAndReadAsync(
        EligibilityFacts facts, string channel, Guid? customerUserId, CancellationToken token, DateTimeOffset? evaluatedAt = null) =>
        DiscoverAndReadBatchAsync([new(Guid.Empty, facts)], channel, customerUserId, token, evaluatedAt);

    internal async Task<IReadOnlyList<EligibilityDecision>> DiscoverAndReadBatchAsync(
        IReadOnlyList<EligibilityContext> contexts, string channel, Guid? customerUserId,
        CancellationToken token, DateTimeOffset? evaluatedAt = null)
    {
        var prepared = await PrepareDiscoveryBatchAsync(contexts, channel, customerUserId, token, evaluatedAt);
        return prepared is null ? [] : (await VerifyPreparedBatchesAsync([prepared], token))[0].Decisions;
    }

    internal async Task<EligibilityPreparedBatch?> PrepareDiscoveryBatchAsync(
        IReadOnlyList<EligibilityContext> contexts, string channel, Guid? customerUserId,
        CancellationToken token, DateTimeOffset? evaluatedAt = null, CampaignRewardWorkBudget? rewardBudget = null,
        Guid? rewardTargetRevision = null, bool compositionInput = false)
    {
        token.ThrowIfCancellationRequested();
        if (contexts.Count == 0) return null;
        var context = EligibilityCommerceScope.Require(commerce);
        var facts = contexts[0].Facts;
        if (contexts.Count > 40 || contexts.Select(x => x.Id).Distinct().Count() != contexts.Count
            || string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(facts.Market)
            || string.IsNullOrWhiteSpace(facts.Currency) || customerUserId == Guid.Empty
            || contexts.Any(x => x.Facts.Market != facts.Market || x.Facts.Currency != facts.Currency
                || x.Facts.HasCart != facts.HasCart))
            throw new ArgumentException("Incomplete or mixed eligibility context.", nameof(contexts));
        var nonempty = contexts.Where(x => x.Facts.Purchases.Count > 0).ToArray();
        if (nonempty.Length == 0) return null;
        var now = evaluatedAt ?? clock.UtcNow;
        var lines = nonempty.SelectMany(x => x.Facts.Purchases).ToArray();
        var sellers = lines.Select(x => x.SellerId).Distinct().ToArray();
        var active = ActiveScope(now, facts.Market, [facts.Currency], sellers,
            context.Edition.Edition == ToobaEdition.Marketplace);
        if (rewardTargetRevision is Guid target) active = active.Where(r => r.RevisionId == target);
        else if (compositionInput)
        {
            // Only the protected targeted lane may evaluate a code campaign.
            // Automatic Best/First must never consider or be blocked by a
            // code-required campaign. Anti-seek on the one-per-revision limits PK
            // happens before candidate fanout; no coupon text is projected.
            var code = db.Set<CampaignLimits>().AsNoTracking().Where(l => l.ClaimPolicy == "code");
            active = active.Where(r => !code.Any(l => l.RevisionId == r.RevisionId));
        }
        var keys = new HashSet<Guid>();
        foreach (var line in lines) AddPurchaseKeys(keys, line);

        if (CanPrunePurchaseKeys(lines, facts.HasCart))
        {
            var lookup = keys.ToArray();
            // A hit is only a candidate; the evaluator checks the exact kind,
            // node and line. Unrelated equal GUIDs can only add work.
            var matching = db.Set<EligibilityMember>().AsNoTracking()
                .Where(m => m.Kind == "condition" && lookup.Contains(m.ReferenceId))
                .Select(m => m.RevisionId);
            var restricted = db.Set<EligibilityHeader>().AsNoTracking()
                .Where(h => h.RequiresPurchaseKey && h.RuleCount > 0);
            active = active.Where(r => matching.Contains(r.RevisionId)
                || !restricted.Any(h => h.RevisionId == r.RevisionId && h.TermsFingerprint == r.TermsFingerprint));
        }

        // Charge the worst relevant context/line fanout BEFORE expanding any candidate.
        // The sentinel is a rejection, not a first-N discovery result.
        long candidateCost = (long)nonempty.Length + lines.Length;
        var candidateQuery = active.Select(r => new { r.RevisionId, r.TermsFingerprint, r.SellerPartyId });
        if (rewardBudget is not null) candidateQuery = candidateQuery.Take(rewardBudget.BoundedTake(candidateCost));
        var candidates = await candidateQuery.ToArrayAsync(token);
        RequireCurrentScope(context, token);
        rewardBudget?.ChargeProduct(candidates.LongLength, candidateCost);
        var batch = nonempty.SelectMany(c => candidates.Where(x => x.SellerPartyId is null
                || c.Facts.Purchases.Any(p => p.SellerId == x.SellerPartyId))
            .Select(x => new EligibilityInput(x.RevisionId, x.TermsFingerprint, channel, c.Facts,
                customerUserId, c.Id, true, c.CartId, c.CartVersion, c.CartSelection))).ToArray();
        if (compositionInput && batch.Length == 0)
            return new(context, facts.Market, facts.Currency, sellers, new HashSet<(Guid, Guid)>(), [],
                new(true, context.Edition.Edition == ToobaEdition.Marketplace, [facts.Currency], [], []));
        return await ReadCoreAsync(batch, now, token, rewardBudget, compositionInput);
    }

    // A valid bundle intentionally has no Offer/Product/Variant keys. With only
    // a boolean routing flag we cannot prove which key family is necessary, so
    // absence of a hit is not proof of False when any such line is present.
    private static bool CanPrunePurchaseKeys(IEnumerable<EligibilityPurchase> lines, bool hasCart) =>
        lines.All(x => x.Bundle is null && (hasCart ? x.HasValidIdentity : x.IsCardReference));

    private static void AddPurchaseKeys(HashSet<Guid> keys, EligibilityPurchase line)
    {
        if (line.OfferId is Guid offer && offer != Guid.Empty) keys.Add(offer);
        if (line.VariantId is Guid variant && variant != Guid.Empty) keys.Add(variant);
        if (line.ProductId is Guid product && product != Guid.Empty) keys.Add(product);
        if (line.SellerId != Guid.Empty) keys.Add(line.SellerId);
    }

    private IQueryable<CampaignContractRevision> ActiveScope(DateTimeOffset instant, string market,
        string[] currencies, Guid[] sellers, bool marketplace) =>
        ActiveScope(db, instant, market, currencies, sellers, marketplace);

    // One local definition of the authoritative active contract for eligibility and
    // economic publication reads; no parallel lifecycle interpretation.
    internal static IQueryable<CampaignContractRevision> ActiveScope(PromotionDbContext db,
        DateTimeOffset instant, string market, string[] currencies, Guid[] sellers, bool marketplace)
    {
        var revisions = db.Set<CampaignContractRevision>().AsNoTracking();
        var campaigns = db.Set<CommercialCampaign>().AsNoTracking();
        // The contract revision number is NOT the commercial concurrency revision.
        // Match the latest durable contract and the same authoritative owner/header.
        // S11's no-participation path intentionally keeps CommercialCampaign in Draft.
        return revisions.Where(r =>
            r.Lifecycle == CampaignContractLifecycles.Active && r.ContractVersion == 1
            && r.ConfirmedAt != null && r.PublishedAt != null && r.ActivatedAt != null
            && r.ActivatedAt <= instant && r.EndedAt == null && r.WithdrawnAt == null && r.SupersededAt == null
            && r.EffectiveFrom <= instant && (r.EffectiveTo == null || instant < r.EffectiveTo)
            && currencies.Contains(r.Currency) && (r.Market == null || r.Market == market)
            && (r.SellerPartyId == null || sellers.Contains(r.SellerPartyId.Value))
            && !revisions.Any(next => next.CampaignId == r.CampaignId && next.RevisionNumber > r.RevisionNumber)
            && campaigns.Any(c => c.CampaignId == r.CampaignId && c.SellerPartyId == r.SellerPartyId
                && c.Market == r.Market && c.Name == r.Name && c.EffectiveFrom == r.EffectiveFrom
                && c.EffectiveTo == r.EffectiveTo
                && (marketplace && r.SellerPartyId == null
                    ? c.Status == CampaignStatuses.Confirmed && c.ConfirmedRevision == r.RevisionNumber
                        && c.ParticipationFingerprint == r.TermsFingerprint && c.ParticipationDeadline == r.ParticipationDeadline
                    : c.Status == CampaignStatuses.Draft && c.ConfirmedRevision == null
                        && c.ParticipationFingerprint == null && c.ParticipationDeadline == null)));
    }

    // SQL projection deliberately excludes the jsonb payload. Npgsql translates string.Length on
    // a jsonb column into a JSON member lookup ('Length'), which is NULL for the frozen rule.
    private sealed class RuleDescriptor
    {
        public Guid RevisionId { get; set; }
        public Guid PromotionId { get; set; }
        public Guid PromotionVersionId { get; set; }
        public int VersionNumber { get; set; }
        public int PayloadLength { get; set; }
    }

    internal async Task<IReadOnlyList<EligibilityDecision>> ReadBatchAsync(
        IReadOnlyList<EligibilityInput> batch, CancellationToken token)
    {
        var prepared = await ReadCoreAsync(batch, clock.UtcNow, token);
        return prepared is null ? [] : (await VerifyPreparedBatchesAsync([prepared], token))[0].Decisions;
    }

    private async Task<EligibilityPreparedBatch?> ReadCoreAsync(
        IReadOnlyList<EligibilityInput> batch, DateTimeOffset now, CancellationToken token,
        CampaignRewardWorkBudget? rewardBudget = null, bool compositionInput = false)
    {
        token.ThrowIfCancellationRequested();
        if (batch.Count == 0) return null;
        var context = EligibilityCommerceScope.Require(commerce);

        var ids = batch.Select(x => x.RevisionId).Distinct().ToArray();
        if (batch.Select(x => (x.ContextId, x.RevisionId)).Distinct().Count() != batch.Count || ids.Contains(Guid.Empty)
            || batch.Any(x => x.Facts.Market != batch[0].Facts.Market || x.Channel != batch[0].Channel
                || x.Facts.Currency != batch[0].Facts.Currency || x.CustomerUserId != batch[0].CustomerUserId
                || x.Facts.HasCart != batch[0].Facts.HasCart)
            || batch.GroupBy(x => x.ContextId).Any(g => g.Any(x => x.Facts != g.First().Facts
                || x.CartId != g.First().CartId || x.CartVersion != g.First().CartVersion
                || x.CartSelection != g.First().CartSelection)))
            throw new ArgumentException("One eligibility batch requires a single buyer and commerce scope.", nameof(batch));

        var market = batch[0].Facts.Market;
        var currency = batch[0].Facts.Currency;
        var baskets = batch.Select(x => x.Facts.Purchases).Distinct<IReadOnlyList<EligibilityPurchase>>(ReferenceEqualityComparer.Instance).ToArray();
        var sellers = baskets.SelectMany(x => x).Select(x => x.SellerId).Distinct().ToArray();
        var marketplace = context.Edition.Edition == ToobaEdition.Marketplace;

        IQueryable<CampaignContractRevision> Active(DateTimeOffset instant) =>
            ActiveScope(instant, market, [currency], sellers, marketplace).Where(r => ids.Contains(r.RevisionId));

        var revisions = await Active(now).ToDictionaryAsync(x => x.RevisionId, token);
        RequireCurrentScope(context, token);
        if (revisions.Count == 0)
            return compositionInput ? new(context, market, currency, sellers, new HashSet<(Guid, Guid)>(), [],
                new(false, marketplace, [currency], [], [])) : null;
        var activeIds = revisions.Keys.ToArray();
        var headers = await db.Set<EligibilityHeader>().AsNoTracking()
            .Where(x => activeIds.Contains(x.RevisionId)).ToDictionaryAsync(x => x.RevisionId, token);
        RequireCurrentScope(context, token);
        // Always query authoritative descriptors; neither candidate selection nor authorization is cached.
        var ruleQuery = db.Set<EligibilityRule>().AsNoTracking().Where(x => activeIds.Contains(x.RevisionId));
        EligibilityRuleIdentity[] rules;
        if (rewardBudget is null)
            rules = await ruleQuery.OrderBy(x => x.PromotionId).Select(x => new EligibilityRuleIdentity(
                x.RevisionId, x.PromotionId, x.PromotionVersionId, x.VersionNumber)).ToArrayAsync(token);
        else
        {
            long ruleCost = baskets.Sum(b => (long)b.Count + 1);
            var take = rewardBudget.BoundedTake(ruleCost);
            RuleDescriptor[] descriptors;
            if (db.Database.IsRelational())
                descriptors = await db.Database.SqlQuery<RuleDescriptor>($"""
                    SELECT revision_id, promotion_id, promotion_version_id, version_number,
                           length(payload::text) AS payload_length
                    FROM promotion.eligibility_rules
                    WHERE revision_id = ANY({activeIds})
                    ORDER BY promotion_id
                    LIMIT {take}
                    """).ToArrayAsync(token);
            else
                descriptors = (await ruleQuery.Select(x => new { x.RevisionId, x.PromotionId,
                    x.PromotionVersionId, x.VersionNumber, PayloadLength = x.Payload.Length })
                    .Take(take).ToArrayAsync(token))
                    .Select(x => new RuleDescriptor { RevisionId = x.RevisionId, PromotionId = x.PromotionId,
                        PromotionVersionId = x.PromotionVersionId, VersionNumber = x.VersionNumber,
                        PayloadLength = x.PayloadLength }).ToArray();
            RequireCurrentScope(context, token);
            rewardBudget.ChargeProduct(descriptors.LongLength, ruleCost);
            // Upper bound on UTF-8 bytes per UTF-16 code unit; precharge before DB/cache payload reads.
            foreach (var row in descriptors) rewardBudget.ChargePayload(4L * row.PayloadLength);
            rules = descriptors.OrderBy(x => x.PromotionId).Select(x => new EligibilityRuleIdentity(
                x.RevisionId, x.PromotionId, x.PromotionVersionId, x.VersionNumber)).ToArray();
        }
        RequireCurrentScope(context, token);
        var grouped = rules.ToLookup(x => x.RevisionId);
        var decoded = await ReadFrozenRulesAsync(rules, revisions, headers, context, market, currency, batch[0].Channel, token);
        RequireCurrentScope(context, token);
        var keys = new HashSet<Guid>();
        foreach (var basket in baskets)
        {
            foreach (var line in basket)
            {
                AddPurchaseKeys(keys, line);
                if (line.BrandId.HasValue) keys.Add(line.BrandId.Value);
                if (line.Categories is not null) keys.UnionWith(line.Categories);
                if (line.CategoriesWithAncestors is not null) keys.UnionWith(line.CategoriesWithAncestors);
            }
        }
        var references = keys.ToArray();
        var buyer = batch[0].CustomerUserId;
        var memberQuery = db.Set<EligibilityMember>().AsNoTracking()
            .Where(x => activeIds.Contains(x.RevisionId) &&
                ((x.Kind == "condition" && references.Contains(x.ReferenceId))
                || (x.Kind == "customer" && x.ReferenceId == buyer)));
        if (rewardBudget is not null) memberQuery = memberQuery.Take(rewardBudget.BoundedTake());
        var members = await memberQuery.ToArrayAsync(token);
        RequireCurrentScope(context, token);
        rewardBudget?.ChargeWork(members.LongLength);
        var matches = members.ToLookup(x => (x.RevisionId, x.Kind, x.SelectionSetId), x => x.ReferenceId);
        var routingMembers = members.Where(x => x.Kind == "condition").ToLookup(x => x.RevisionId, x => x.ReferenceId);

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
        rewardBudget?.ChargeWork(probes.LongLength);
        IReadOnlyDictionary<AudienceProbe, bool?> answers = new Dictionary<AudienceProbe, bool?>();
        if (probes.Length > 0 && buyer is Guid user && user != Guid.Empty)
        {
            try { answers = await membership.ProbeBatchAsync(probes, user, token); }
            catch (Exception ex) when (!token.IsCancellationRequested
                && ex is ContractOperationException or SemanticException or TimeoutException or DbException)
            { /* No proof for typed leaves; unrelated campaigns remain evaluable. */ }
        }
        RequireCurrentScope(context, token);
        var consentRead = marketplace && revisions.Values.Any(x => x.SellerPartyId is null)
            ? await ReadConsentsAsync(Active(now), sellers, token, rewardBudget, compositionInput) : SellingConsentRead.Empty();
        var consent = consentRead.Allowed;
        RequireCurrentScope(context, token);
        var output = new List<EligibilityDecision>();
        var pending = new List<(CampaignContractRevision Revision, EligibilityRuleIdentity Rule, EligibilityRuleWork Work)>();
        var audienceByRevision = new Dictionary<Guid, bool?>();
        var contextKeys = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var input in batch.OrderBy(x => x.ContextId).ThenBy(x => x.RevisionId))
        {
            token.ThrowIfCancellationRequested();
            var id = input.RevisionId;
            if (!revisions.TryGetValue(id, out var revision)) continue;
            var fingerprint = revision.TermsFingerprint;
            if (!headers.TryGetValue(id, out var header) || header.TermsFingerprint != fingerprint
                || fingerprint != input.TermsFingerprint || header.RuleCount <= 0 || grouped[id].Count() != header.RuleCount
                || grouped[id].Any(r => r.PromotionId == Guid.Empty || r.PromotionVersionId == Guid.Empty || r.VersionNumber < 1)
                || grouped[id].Select(r => r.PromotionVersionId).Distinct().Count() != header.RuleCount)
            {
                output.Add(new(input.ContextId, revision.CampaignId, id, revision.RevisionNumber,
                    null, null, null, fingerprint, null, "RECONFIRM_REQUIRED", [], [], [], []));
                continue;
            }
            if (!contextKeys.TryGetValue(input.ContextId, out var purchaseKeys))
            {
                purchaseKeys = [];
                foreach (var line in input.Facts.Purchases) AddPurchaseKeys(purchaseKeys, line);
                contextKeys.Add(input.ContextId, purchaseKeys);
            }
            if (input.Discovered && header.RequiresPurchaseKey
                && CanPrunePurchaseKeys(input.Facts.Purchases, input.Facts.HasCart)
                && !routingMembers[id].Any(purchaseKeys.Contains))
                continue;

            if (!audienceByRevision.TryGetValue(id, out var audience))
            {
                audience = await FrozenAudience.MatchAsync(revision.CampaignId, header, input,
                    requests.GetValueOrDefault(id), answers, matches);
                audienceByRevision.Add(id, audience);
            }
            var lines = input.Facts.Purchases.Where(x => revision.SellerPartyId is { } seller
                ? seller == x.SellerId : !marketplace || consent.Contains((id, x.SellerId))).ToArray();
            // Only the authorized lines of THIS context can contribute membership facts.
            var permittedReferences = new HashSet<Guid>();
            foreach (var line in lines)
            {
                AddPurchaseKeys(permittedReferences, line);
                if (line.BrandId is Guid brand) permittedReferences.Add(brand);
                if (line.Categories is not null) permittedReferences.UnionWith(line.Categories);
                if (line.CategoriesWithAncestors is not null) permittedReferences.UnionWith(line.CategoriesWithAncestors);
            }
            foreach (var rule in grouped[id])
            {
                EligibilityDecision Result(bool? value, string reason) =>
                    new(input.ContextId, revision.CampaignId, id, revision.RevisionNumber,
                        rule.PromotionId, rule.PromotionVersionId, rule.VersionNumber, fingerprint,
                        value, reason, [], [], [], []);
                if (audience != true || lines.Length == 0)
                {
                    output.Add(Result(audience == true ? false : audience, audience == true ? "SELLER" : "AUDIENCE"));
                    continue;
                }
                var frozen = decoded.GetValueOrDefault((id, rule.PromotionId));
                if (frozen is null || frozen.SellerPartyId != revision.SellerPartyId
                    || (frozen.Market != null && frozen.Market != market)
                    || (frozen.Currency != null && frozen.Currency != currency)
                    || (frozen.SalesChannel != null && frozen.SalesChannel != input.Channel)
                    || now < frozen.EffectiveFrom || now >= frozen.EffectiveTo)
                {
                    output.Add(Result(null, "RULE_SCOPE"));
                    continue;
                }
                rewardBudget?.ChargeProduct(1L + frozen.Nodes.Count() + frozen.Sets.Count(), 1L + lines.Length);
                var conditionMembers = frozen.Sets.ToDictionary(x => x.NodeId,
                    x => (IReadOnlySet<Guid>)matches[(id, "condition", x.SelectionSetId)]
                        .Where(permittedReferences.Contains).ToHashSet());
                var facts = input.Facts with { Purchases = lines, Members = conditionMembers, Minimums = frozen.Minimums,
                    AuthorizedSellers = lines.Select(x => x.SellerId).ToHashSet() };
                pending.Add((revision, rule, new(new(input.ContextId, id, rule.PromotionId, rule.PromotionVersionId),
                    revision.CampaignId, revision.SellerPartyId, buyer, input.Channel, facts, frozen.Nodes)));
            }
        }

        var carts = batch.GroupBy(x => x.ContextId).ToDictionary(g => g.Key, g => (g.First().CartId, g.First().CartVersion));
        var selections = batch.GroupBy(x => x.ContextId).ToDictionary(g => g.Key, g => g.First().CartSelection);
        var factRequests = EligibilityContextFactLoader.Requests(pending.Select(x => x.Work).ToArray(), context, now, carts, selections);
        RequireCurrentScope(context, token);
        var loaded = await new EligibilityContextFactLoader(sources ?? []).ReadAsync(factRequests, token,
            () => RequireCurrentScope(context, token));
        RequireCurrentScope(context, token);
        foreach (var (revision, rule, work) in pending)
        {
            token.ThrowIfCancellationRequested();
            var (facts, versions) = EligibilityContextFactLoader.Apply(work, loaded);
            var match = CampaignConditionEvaluator.Evaluate(rule.PromotionVersionId, work.Nodes, facts);
            var hits = match.Eligible == true && facts.HasCart ? match.LineIds.ToHashSet() : new HashSet<Guid>();
            output.Add(new(work.Key.ContextId, revision.CampaignId, revision.RevisionId, revision.RevisionNumber,
                rule.PromotionId, rule.PromotionVersionId, rule.VersionNumber, revision.TermsFingerprint,
                match.Eligible, match.Eligible switch { true => "MATCH", false => "CONDITIONS", null => "UNKNOWN" },
                hits.Order().ToArray(), facts.Purchases.Where(x => hits.Contains(x.LineId)).OrderBy(x => x.LineId).ToArray(),
                match.Eligible == true && facts.HasCart ? match.Quantities ?? [] : [], versions,
                decoded.GetValueOrDefault((revision.RevisionId, rule.PromotionId))?.EffectiveTo,
                revision.SellerPartyId, grouped[revision.RevisionId].Count()));
        }

        RequireCurrentScope(context, token);
        CampaignCompositionEvidence? composition = null;
        if (compositionInput)
        {
            // Projection is made from the actual immutable revision used by the rule reader.
            // A revision lost after discovery is unknown, not an absent/negative candidate.
            var actualIds = output.Select(x => x.RevisionId).ToHashSet();
            rewardBudget?.ChargeWork((long)actualIds.Count + consentRead.Evidence.Count);
            composition = new(revisions.Count == ids.Length, marketplace, [currency],
                revisions.Values.Where(r => actualIds.Contains(r.RevisionId)).Select(r => new CampaignCompositionRevisionHeader(
                    r.RevisionId, r.CampaignId, r.RevisionNumber, r.TermsFingerprint, r.Currency, r.SellerPartyId,
                    r.Market, r.CombinableWithCampaigns, r.AllowSellerGiftReplacement, r.EffectiveFrom, r.EffectiveTo,
                    r.ConfirmedAt, r.PublishedAt, r.ActivatedAt, r.ParticipationDeadline)).OrderBy(r => r.RevisionId).ToArray(),
                consentRead.Evidence.Where(c => actualIds.Contains(c.RevisionId)).ToArray());
        }
        return new(context, market, currency, sellers, consent, output, composition);
    }

    private async Task<SellingConsentRead> ReadConsentsAsync(
        IQueryable<CampaignContractRevision> active, Guid[] sellers, CancellationToken token,
        CampaignRewardWorkBudget? rewardBudget = null, bool includeEvidence = false)
    {
        var query = (from r in active
                          join c in db.Set<CommercialCampaign>().AsNoTracking() on r.CampaignId equals c.CampaignId
                          join p in db.Set<CampaignParticipationRequest>().AsNoTracking() on r.CampaignId equals p.CampaignId
                          where r.SellerPartyId == null && c.SellerPartyId == null
                              && c.Status == CampaignStatuses.Confirmed
                              && c.ConfirmedRevision == r.RevisionNumber && c.ParticipationFingerprint == r.TermsFingerprint
                              && p.CampaignRevision == r.RevisionNumber && p.TermsFingerprint == r.TermsFingerprint
                              && p.ResponseDeadline == r.ParticipationDeadline
                              && p.RespondedAt != null && p.RespondedAt < p.ResponseDeadline
                              && sellers.Contains(p.SellerPartyId) && p.Status == CampaignParticipationStatuses.Accepted
                          select new { r.RevisionId, p.RequestId, p.SellerPartyId, p.Roles, p.RespondedAt, p.ResponseDeadline });
        if (rewardBudget is not null) query = query.Take(rewardBudget.BoundedTake());
        var rows = await query.ToArrayAsync(token);
        rewardBudget?.ChargeWork(rows.LongLength);
        var accepted = rows.Where(x => IsTimelySellingConsent(x.Roles, x.RespondedAt, x.ResponseDeadline)).ToArray();
        return new(accepted.Select(x => (x.RevisionId, x.SellerPartyId)).ToHashSet(),
            includeEvidence ? accepted.Select(x => new CampaignCompositionSellingConsent(x.RevisionId, x.RequestId,
                x.SellerPartyId, x.Roles, x.RespondedAt!.Value, x.ResponseDeadline))
                .OrderBy(x => x.RevisionId).ThenBy(x => x.SellerPartyId).ThenBy(x => x.RequestId).ToArray() : []);
    }

    internal static bool IsTimelySellingConsent(string? roles, DateTimeOffset? respondedAt, DateTimeOffset deadline) =>
        respondedAt is DateTimeOffset at && at < deadline
        && roles is not null && roles.Split(',').Contains(PromotionParticipationRoles.Selling);

    // One final fence for the entire request, not a series of fences that can
    // leave earlier currencies stale while a later currency reads owner facts.
    internal async Task<IReadOnlyList<EligibilityPreparedBatch>> VerifyPreparedBatchesAsync(
        IReadOnlyList<EligibilityPreparedBatch> batches, CancellationToken token,
        IReadOnlyDictionary<Guid, string>? rewardHashes = null,
        Func<CancellationToken, Task>? verifyPromotionOwnerFacts = null, CampaignRewardWorkBudget? rewardBudget = null)
    {
        token.ThrowIfCancellationRequested();
        bool compositionInput = batches.Any(b => b.Composition is not null);
        if (rewardHashes is not { Count: > 0 } && verifyPromotionOwnerFacts is not null)
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardFinalFenceMissingIdentity);
        if (rewardHashes is not { Count: > 0 } && !compositionInput)
            return await VerifyPreparedBatchesCoreAsync(batches, token, rewardHashes, rewardBudget);

        // S13 only: all Promotion authorization and immutable identity reads observe
        // one MVCC snapshot, after math/cart/selection/external partner reads. A scope
        // unable to provide this observation must not return a positive reward.
        if (!db.Database.IsRelational())
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardFinalFenceRequiresRelationalSnapshot);
        var context = EligibilityCommerceScope.Require(commerce);
        RequireCurrentScope(context, token);

        async Task<IReadOnlyList<EligibilityPreparedBatch>> VerifyAsync()
        {
            var verified = await VerifyPreparedBatchesCoreAsync(batches, token, rewardHashes, rewardBudget);
            RequireCurrentScope(context, token);
            if (verifyPromotionOwnerFacts is not null) await verifyPromotionOwnerFacts(token);
            RequireCurrentScope(context, token);
            return verified;
        }

        if (db.Database.CurrentTransaction is not null)
        {
            // An existing transaction could have acquired its snapshot BEFORE math.
            // Do not reuse even a stronger isolation level whose observation is too old.
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardFinalFenceExistingTransaction);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var result = await VerifyAsync();
        await transaction.CommitAsync(token);
        RequireCurrentScope(context, token);
        return result;
    }

    private async Task<IReadOnlyList<EligibilityPreparedBatch>> VerifyPreparedBatchesCoreAsync(
        IReadOnlyList<EligibilityPreparedBatch> batches, CancellationToken token,
        IReadOnlyDictionary<Guid, string>? rewardHashes, CampaignRewardWorkBudget? rewardBudget)
    {
        token.ThrowIfCancellationRequested();
        if (batches.Count == 0) return [];
        var context = EligibilityCommerceScope.Require(commerce);
        var market = batches[0].Market;
        if (batches.Any(b => !ReferenceEquals(b.Context, context) || b.Market != market))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.EligibilityCommerceChangedEvaluation);
        var ids = batches.SelectMany(b => b.Decisions).Select(d => d.RevisionId).Distinct().ToArray();
        if (ids.Length == 0) return batches;
        var currencies = batches.Select(b => b.Currency).Distinct().ToArray();
        var sellers = batches.SelectMany(b => b.Sellers).Distinct().ToArray();
        var marketplace = context.Edition.Edition == ToobaEdition.Marketplace;
        var checkedAt = clock.UtcNow;
        var active = ActiveScope(checkedAt, market, currencies, sellers, marketplace)
            .Where(r => ids.Contains(r.RevisionId));
        void RequireScope()
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(context, EligibilityCommerceScope.Require(commerce)))
                throw new InvalidOperationException(EligibilityInvariantDiagnostics.EligibilityCommerceChangedVerification);
        }

        rewardBudget?.ChargeWork(ids.LongLength);
        // Exact S11 header projection in the already-batched final read; no owner I/O per candidate.
        var latest = await active.Select(r => new CampaignCompositionRevisionHeader(
                r.RevisionId, r.CampaignId, r.RevisionNumber, r.TermsFingerprint, r.Currency, r.SellerPartyId,
                r.Market, r.CombinableWithCampaigns, r.AllowSellerGiftReplacement, r.EffectiveFrom, r.EffectiveTo,
                r.ConfirmedAt, r.PublishedAt, r.ActivatedAt, r.ParticipationDeadline))
            .ToDictionaryAsync(r => r.RevisionId, token);
        RequireScope();
        var refreshedRead = marketplace && latest.Values.Any(r => r.SellerPartyId is null)
            ? await ReadConsentsAsync(active, sellers, token, rewardBudget, batches.Any(b => b.Composition is not null))
            : SellingConsentRead.Empty();
        var refreshed = refreshedRead.Allowed;
        RequireScope();
        var invalidRewards = new HashSet<Guid>();
        if (rewardHashes is { Count: > 0 })
        {
            var loaded = new Dictionary<Guid, string>();
            // Only active, unique positive decisions from the same prepared batch may
            // cause a reward lookup. Reprove exact frozen rule/header identity too.
            var eligible = batches.SelectMany(b => b.Decisions.Where(d => d.Eligible == true))
                .GroupBy(d => d.RevisionId).Where(g => g.Count() == 1)
                .Select(g => g.Single()).Where(d => CampaignRewardSnapshotReader.IsRewardCandidate(d)
                    && rewardHashes.ContainsKey(d.RevisionId)
                    && latest.TryGetValue(d.RevisionId, out var r) && r.CampaignId == d.CampaignId
                    && r.RevisionNumber == d.CampaignRevision && r.TermsFingerprint == d.TermsFingerprint)
                .ToDictionary(d => d.RevisionId);
            foreach (var chunk in eligible.Keys.Chunk(200))
            {
                RequireScope();
                var keys = chunk.ToArray();
                // Same frozen revision/header/rule/reward identity in one roundtrip.
                // Group before validating the exact rule, so ambiguous rows cannot
                // disappear because a filter selected only the favorable rule.
                var rows = await (from h in db.Set<EligibilityHeader>().AsNoTracking()
                                  join rule in db.Set<EligibilityRule>().AsNoTracking()
                                      on h.RevisionId equals rule.RevisionId
                                  join reward in db.Set<CampaignRewardSnapshot>().AsNoTracking()
                                      on h.RevisionId equals reward.RevisionId
                                  where keys.Contains(h.RevisionId) && h.RuleCount == 1
                                      && reward.Format == CampaignRewardSnapshotCodec.Format
                                      && reward.Algorithm == CampaignRewardSnapshotCodec.Algorithm
                                  select new { h.RevisionId, h.TermsFingerprint, rule.PromotionId,
                                      rule.PromotionVersionId, rule.VersionNumber, reward.CampaignId,
                                      RewardFingerprint = reward.TermsFingerprint, reward.PayloadHash }).ToArrayAsync(token);
                RequireScope();
                foreach (var row in rows.GroupBy(r => r.RevisionId).Where(g => g.Count() == 1).Select(g => g.Single()))
                {
                    var d = eligible[row.RevisionId];
                    if (row.TermsFingerprint == d.TermsFingerprint && row.PromotionId == d.PromotionId
                        && row.PromotionVersionId == d.VersionId && row.VersionNumber == d.RuleVersion
                        && latest.TryGetValue(row.RevisionId, out var latestRevision)
                        && latestRevision.CampaignId == row.CampaignId
                        && latestRevision.TermsFingerprint == row.RewardFingerprint)
                        loaded.Add(row.RevisionId, row.PayloadHash);
                }
            }
            foreach (var pair in rewardHashes)
                if (!loaded.TryGetValue(pair.Key, out var hash) || hash != pair.Value)
                    invalidRewards.Add(pair.Key);
        }
        RequireScope();

        var verified = batches.Select(batch =>
        {
            token.ThrowIfCancellationRequested();
            var batchIds = batch.Decisions.Select(d => d.RevisionId).ToHashSet();
            var batchSellers = batch.Sellers.ToHashSet();
            var previous = batch.Consents.Where(x => batchIds.Contains(x.Revision)).ToHashSet();
            var current = refreshed.Where(x => batchIds.Contains(x.Revision) && batchSellers.Contains(x.Seller)).ToHashSet();
            var changed = previous.Except(current).Concat(current.Except(previous)).Select(x => x.Revision).ToHashSet();
            var decisions = batch.Decisions.Select(x =>
                    !latest.TryGetValue(x.RevisionId, out var revision) || revision.TermsFingerprint != x.TermsFingerprint
                    || revision.CampaignId != x.CampaignId || revision.RevisionNumber != x.CampaignRevision
                    || revision.Currency != batch.Currency
                    || (revision.SellerPartyId is Guid seller && !batchSellers.Contains(seller))
                    || changed.Contains(x.RevisionId) || invalidRewards.Contains(x.RevisionId)
                    || (x.Eligible == true && (x.RuleEffectiveTo <= checkedAt || revision.SellerPartyId != x.CampaignSellerId))
                    ? x with { Eligible = null, Lines = [], Purchases = [], Quantities = [], SourceVersions = [], Reason = "STALE_REVISION" } : x)
                .OrderBy(x => x.ContextId).ThenBy(x => x.CampaignId).ThenBy(x => x.RevisionId)
                .ThenBy(x => x.PromotionId).ThenBy(x => x.VersionId).ToArray();
            var composition = batch.Composition;
            if (composition is not null)
            {
                var currentHeaders = batchIds.Where(latest.ContainsKey).Select(id => latest[id]).OrderBy(r => r.RevisionId).ToArray();
                var currentConsents = refreshedRead.Evidence.Where(c => batchIds.Contains(c.RevisionId)
                    && batchSellers.Contains(c.SellerPartyId)).ToArray();
                rewardBudget?.ChargeWork((long)currentHeaders.Length + currentConsents.Length);
                // Even unchanged selling permission is insufficient if the exact accepted letter changed.
                composition = composition with { Complete = CampaignCompositionInputReader.MatchesFence(composition, currentHeaders, currentConsents) };
            }
            return batch with { Decisions = decisions, Composition = composition };
        }).ToArray();
        RequireScope();
        return verified;
    }
}
