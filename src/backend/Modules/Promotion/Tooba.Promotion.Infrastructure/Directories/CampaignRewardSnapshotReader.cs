using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Encoded typed immutable terms only, never EF entities, mutable price, stock, consent or decisions.
internal sealed record RewardCachePayload(string CacheIdentity, Guid RevisionId, Guid CampaignId,
    string TermsFingerprint, int Format, int Algorithm, string PayloadHash, string Payload)
{
    internal CampaignRewardSnapshot ToRow() => new() { RevisionId = RevisionId, CampaignId = CampaignId,
        TermsFingerprint = TermsFingerprint, Format = Format, Algorithm = Algorithm, PayloadHash = PayloadHash, Payload = Payload };
}
internal sealed record RewardSnapshotRead(CampaignRewardSnapshotTerms Terms, string PayloadHash, int PayloadBytes);

internal sealed class CampaignRewardSnapshotReader(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICacheBatch? cache = null, ICacheKeyBuilder? keys = null, CacheBatchSettings? settings = null,
    CampaignRewardLoadCoordinator? coordinator = null)
{
    private sealed record Request(EligibilityDecision Decision, string Currency, CacheKey? Key,
        int PayloadBytes = 0, string? PayloadHash = null);
    // SQL projection deliberately excludes the potentially oversized payload.
    private sealed class SnapshotSize
    {
        public Guid RevisionId { get; set; }
        public int PayloadBytes { get; set; }
        public string PayloadHash { get; set; } = string.Empty;
    }
    private sealed record Claimed(Request Request, TaskCompletionSource<RewardCachePayload?>? Slot);
    private sealed record Loaded(RewardSnapshotRead Read, RewardCachePayload? Payload);

    // Only positive, server-prepared S12 candidates can enter the version-bound reader.
    internal async Task<IReadOnlyDictionary<Guid, RewardSnapshotRead>> ReadAsync(PreparedCartEligibility prepared,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        if (!ReferenceEquals(context, prepared.Context) || prepared.Batches.Any(b => !ReferenceEquals(context, b.Context)
            || b.Market != prepared.Cart.Market))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardSnapshotContextUnresolved);
        RequireScope(context, token);
        if (!prepared.Batches.Any(b => b.Decisions.Any(d => d.Eligible == true)))
            return new Dictionary<Guid, RewardSnapshotRead>();
        budget.ChargeWork((long)prepared.Cart.Lines.Count + prepared.Cart.BundleLines.Count);
        var paid = IndexPaidCart(prepared, token);
        var channel = prepared.Cart.Channel.ToString();
        var enabled = cache is not null && keys is not null && settings is { Enabled: true };
        var requests = prepared.Batches.SelectMany(b => b.Decisions.Where(d => d.Eligible == true)
                .Select(d => (Decision: d, Batch: b)))
            .GroupBy(x => x.Decision.RevisionId)
            // Even an invalid duplicate positive decision makes this revision ambiguous.
            .Where(g => g.Count() == 1).Select(g => g.Single())
            .Where(x => paid.TryGetValue(x.Batch.Currency, out var lines)
                && MatchesPaidCart(prepared.Cart.CartId, x.Decision, lines)
                && HasSellingConsent(x.Decision, context.Edition.Edition == ToobaEdition.Marketplace, x.Batch.Consents))
            .Select(x => new Request(x.Decision, x.Batch.Currency, enabled
                ? CampaignEligibilitySnapshotReader.TryImmutableKey(
                    new(x.Decision.RevisionId, x.Decision.PromotionId!.Value, x.Decision.VersionId!.Value, x.Decision.RuleVersion!.Value),
                    x.Decision.CampaignId, x.Decision.CampaignSellerId, x.Decision.TermsFingerprint, context,
                    x.Batch.Market, x.Batch.Currency, channel, keys!, "promotion-reward", "snapshot",
                    CampaignRewardSnapshotCodec.Format, CampaignRewardSnapshotCodec.Algorithm) : null)).ToArray();
        // Get authoritative octet lengths and digests once, before any cache or DB
        // payload is materialized. No pessimistic 4 MiB assumption for small documents.
        var sized = await ReadSizesAsync(requests, context, budget, token);
        var output = new Dictionary<Guid, RewardSnapshotRead>();
        for (var start = 0; start < sized.Length;)
        {
            token.ThrowIfCancellationRequested();
            int end = start;
            long bytes = 0;
            // Count and actual bytes bound temporary peak independently of the request budget.
            // A JSON string in a cache envelope has bounded expansion; noncacheable rows
            // still participate in the immutable read coordinator without a cache write.
            while (end < sized.Length && end - start < 200)
            {
                long next = CanCache(sized[end]) ? CacheUpperBound(sized[end]) : sized[end].PayloadBytes;
                if (end > start && bytes + next > 8L * 1024 * 1024) break;
                bytes += next;
                end++;
            }
            var chunk = sized[start..end];
            start = end;
            if (!enabled)
                foreach (var item in await ReadDbAsync(chunk, context, token)) output.Add(item.Key, item.Value.Read);
            else await ReadCachedAsync(chunk, output, context, token);
        }
        RequireScope(context, token);
        return output;
    }

    private static long CacheUpperBound(Request request) => 6L * request.PayloadBytes + 1024;

    private bool CanCache(Request request) => request.Key.HasValue && settings is { MaxEntryBytes: > 0 }
        && CacheUpperBound(request) <= settings.MaxEntryBytes && CacheUpperBound(request) <= 8L * 1024 * 1024;

    private async Task<Request[]> ReadSizesAsync(Request[] requests, CommerceContext context,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var result = new List<Request>(requests.Length);
        foreach (var chunk in requests.Chunk(2000))
        {
            RequireScope(context, token);
            var ids = chunk.Select(x => x.Decision.RevisionId).ToArray();
            SnapshotSize[] rows;
            if (db.Database.IsRelational())
                rows = await db.Database.SqlQuery<SnapshotSize>($"""
                    SELECT revision_id, octet_length(payload) AS payload_bytes, payload_hash
                    FROM promotion.campaign_reward_snapshots
                    WHERE revision_id = ANY({ids}) AND octet_length(payload) <= {CampaignRewardSnapshotCodec.MaxPayloadBytes}
                    """).ToArrayAsync(token);
            else
                rows = (await db.Set<CampaignRewardSnapshot>().AsNoTracking().Where(r => ids.Contains(r.RevisionId))
                    .Select(r => new { r.RevisionId, r.Payload, r.PayloadHash }).ToArrayAsync(token))
                    .Select(r => new SnapshotSize { RevisionId = r.RevisionId,
                        PayloadBytes = Encoding.UTF8.GetByteCount(r.Payload), PayloadHash = r.PayloadHash }).ToArray();
            RequireScope(context, token);
            var byId = rows.ToDictionary(r => r.RevisionId);
            foreach (var request in chunk)
                if (byId.TryGetValue(request.Decision.RevisionId, out var row)
                    && row.PayloadBytes is > 0 and <= CampaignRewardSnapshotCodec.MaxPayloadBytes
                    && row.PayloadHash is { Length: 64 })
                {
                    budget.ChargePayload(row.PayloadBytes);
                    result.Add(request with { PayloadBytes = row.PayloadBytes, PayloadHash = row.PayloadHash });
                }
        }
        return result.ToArray();
    }

    private void RequireScope(CommerceContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(context, EligibilityCommerceScope.Require(commerce)))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardSnapshotContextChanged);
    }

    // These records are passed unchanged by S12 from the authorized owner-derived
    // paid partition into its matched-line decision. No caller-supplied price,
    // seller, foreign line or other currency can substitute for that exact record.
    internal static bool MatchesPaidCart(Guid cartId, EligibilityDecision decision,
        IReadOnlyDictionary<Guid, EligibilityPurchase> paid) =>
        IsRewardCandidate(decision) && decision.ContextId == cartId
        && decision.Purchases.All(p => paid.TryGetValue(p.LineId, out var line) && line == p);

    internal static bool HasSellingConsent(EligibilityDecision decision, bool marketplace,
        IReadOnlySet<(Guid Revision, Guid Seller)> consents) =>
        !marketplace || decision.CampaignSellerId.HasValue
        || decision.Purchases.All(p => consents.Contains((decision.RevisionId, p.SellerId)));

    private static Dictionary<string, Dictionary<Guid, EligibilityPurchase>> IndexPaidCart(PreparedCartEligibility prepared, CancellationToken token)
    {
        var result = new Dictionary<string, Dictionary<Guid, EligibilityPurchase>>(StringComparer.Ordinal);
        if (prepared.PaidPurchases is null) return result;
        var authorized = CampaignCartEligibilityReader.Partition(prepared.Cart);
        if (authorized.Count != prepared.PaidPurchases.Count) return result;
        foreach (var (currency, partition) in authorized)
        {
            token.ThrowIfCancellationRequested();
            if (!prepared.PaidPurchases.TryGetValue(currency, out var lines)
                || lines.Count != partition.Offers.Count + partition.Bundles.Count) return [];
            var indexed = new Dictionary<Guid, EligibilityPurchase>();
            foreach (var line in lines)
            {
                token.ThrowIfCancellationRequested();
                if (!line.HasValidIdentity || !indexed.TryAdd(line.LineId, line)) return [];
            }
            foreach (var offer in partition.Offers)
                if (!indexed.TryGetValue(offer.LineId, out var offerLine) || offerLine.OfferId != offer.OfferId
                    || offerLine.SellerId != offer.SellerId || offerLine.VariantId != offer.VariantId
                    || offerLine.Quantity != offer.Quantity
                    || (offerLine.MerchandisingCampaignId != offer.MerchandisingCampaignId
                        && (offerLine.MerchandisingCampaignId is not null || offerLine.SalePrice is not null || offerLine.PriceId is not null)))
                    return [];
            foreach (var bundle in partition.Bundles)
                if (!indexed.TryGetValue(bundle.LineId, out var bundleLine) || bundleLine.Bundle?.BundleId != bundle.Key.BundleId
                    || bundleLine.Bundle?.BundleRevision != bundle.Key.BundleRevision
                    || bundleLine.SellerId != bundle.SellerId || bundleLine.Quantity != bundle.Quantity
                    || bundleLine.BundleCompositionFingerprint != bundle.CompositionFingerprint)
                    return [];
            result.Add(currency, indexed);
        }
        return result;
    }

    internal static bool IsRewardCandidate(EligibilityDecision d) =>
        d.Eligible == true && d.RuleCount == 1 && d.ContextId != Guid.Empty && d.CampaignId != Guid.Empty
        && d.RevisionId != Guid.Empty && d.CampaignRevision > 0
        && d.TermsFingerprint is { Length: 64 } && d.TermsFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
        && d.PromotionId is Guid promotion && promotion != Guid.Empty
        && d.VersionId is Guid version && version != Guid.Empty && d.RuleVersion > 0
        && d.Lines is { Count: > 0 } && d.Purchases is not null && d.Lines.Distinct().Count() == d.Lines.Count
        && d.Purchases.Count == d.Lines.Count
        && d.Purchases.All(p => p is not null && p.HasValidIdentity && (d.CampaignSellerId is null || p.SellerId == d.CampaignSellerId))
        && d.Purchases.Select(p => p.LineId).ToHashSet().SetEquals(d.Lines);

    private async Task ReadCachedAsync(Request[] requests, Dictionary<Guid, RewardSnapshotRead> output,
        CommerceContext context, CancellationToken token)
    {
        RequireScope(context, token);
        var cacheKeys = requests.Where(CanCache).Select(r => r.Key!.Value).ToArray();
        var hits = cacheKeys.Length == 0 ? new Dictionary<CacheKey, RewardCachePayload?>()
            : await cache!.GetManyAsync<RewardCachePayload>(cacheKeys, token);
        RequireScope(context, token);
        var misses = new List<Request>();
        foreach (var request in requests)
        {
            if (request.Key is CacheKey key && hits.TryGetValue(key, out var hit)
                && Decode(request, hit) is { } read) output.Add(request.Decision.RevisionId, read);
            else misses.Add(request);
        }
        // Claim all keys before I/O. Release owners before waiting on any overlapping batch.
        var owners = new List<Claimed>();
        var waiters = new List<Claimed>();
        foreach (var request in misses)
        {
            if (request.Key is CacheKey key && settings!.StampedeProtection && coordinator is not null)
            {
                var (slot, owner) = coordinator.Claim(key);
                (owner ? owners : waiters).Add(new(request, slot));
            }
            else owners.Add(new(request, null));
        }
        try
        {
            var policies = owners.Where(o => CanCache(o.Request)).ToDictionary(o => o.Request.Key!.Value,
                _ => CachePolicy.Expiring(TimeSpan.FromTicks(Math.Max(1L,
                    (long)(settings!.AbsoluteExpiration.Ticks * (1.0 - Random.Shared.NextDouble() * 0.1))))));
            var fences = policies.Count == 0 ? new Dictionary<CacheKey, CacheWriteFence>()
                : await cache!.CaptureWriteFencesAsync(policies.Select(p => new CacheWriteIntent(p.Key, p.Value)).ToArray(), token);
            RequireScope(context, token);
            var loaded = await ReadDbAsync(owners.Select(o => o.Request).ToArray(), context, token);
            RequireScope(context, token);
            var writes = new List<CacheBatchWrite<RewardCachePayload>>();
            foreach (var owner in owners)
            {
                var read = loaded.GetValueOrDefault(owner.Request.Decision.RevisionId);
                if (read is not null) output.Add(owner.Request.Decision.RevisionId, read.Read);
                if (owner.Slot is { } slot)
                {
                    // A valid bounded payload is shared even if the provider cannot write it.
                    slot.TrySetResult(read?.Payload);
                }
                if (read?.Payload is { } payload && CanCache(owner.Request) && owner.Request.Key is CacheKey key && fences.TryGetValue(key, out var fence))
                    writes.Add(new(key, payload, policies[key], fence));
            }
            RequireScope(context, token);
            if (writes.Count > 0) await cache!.SetManyAsync(writes, token);
            RequireScope(context, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            foreach (var owner in owners) owner.Slot?.TrySetCanceled(token);
            throw;
        }
        catch (Exception ex)
        {
            foreach (var owner in owners)
                if (owner.Slot is { } slot && slot.TrySetException(ex)) _ = slot.Task.Exception;
            throw;
        }
        finally
        {
            foreach (var owner in owners)
                if (owner.Slot is { } slot && owner.Request.Key is CacheKey key) coordinator!.Release(key, slot);
        }
        var reload = new List<Request>();
        foreach (var waiter in waiters)
        {
            try
            {
                RequireScope(context, token);
                var payload = await waiter.Slot!.Task.WaitAsync(token);
                RequireScope(context, token);
                if (payload is null) continue;
                if (Decode(waiter.Request, payload) is { } read) output.Add(waiter.Request.Decision.RevisionId, read);
                else reload.Add(waiter.Request with { Key = null });
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && waiter.Slot!.Task.IsCanceled)
            {
                reload.Add(waiter.Request with { Key = null });
            }
        }
        foreach (var read in await ReadDbAsync(reload, context, token)) output.Add(read.Key, read.Value.Read);
    }

    private async Task<Dictionary<Guid, Loaded>> ReadDbAsync(IReadOnlyCollection<Request> requests, CommerceContext context, CancellationToken token)
    {
        RequireScope(context, token);
        if (requests.Count == 0) return [];
        var byId = requests.ToDictionary(r => r.Decision.RevisionId);
        var ids = byId.Keys.ToArray();
        // Include size/hash in the actual SQL predicate, not just in a subsequent
        // managed validation. Even unexpected storage drift cannot materialize a bigger row.
        CampaignRewardSnapshot[] rows;
        if (db.Database.IsRelational())
        {
            var sizes = ids.Select(id => byId[id].PayloadBytes).ToArray();
            var hashes = ids.Select(id => byId[id].PayloadHash!).ToArray();
            rows = await db.Set<CampaignRewardSnapshot>().FromSqlInterpolated($"""
                SELECT r.* FROM promotion.campaign_reward_snapshots r
                JOIN unnest({ids}::uuid[], {sizes}::integer[], {hashes}::text[]) AS k(revision_id, payload_bytes, payload_hash)
                  ON k.revision_id = r.revision_id AND k.payload_hash = r.payload_hash
                 AND k.payload_bytes = octet_length(r.payload)
                WHERE octet_length(r.payload) <= {CampaignRewardSnapshotCodec.MaxPayloadBytes}
                """).AsNoTracking().ToArrayAsync(token);
        }
        else
            rows = await db.Set<CampaignRewardSnapshot>().AsNoTracking()
                .Where(r => ids.Contains(r.RevisionId) && r.Payload.Length <= CampaignRewardSnapshotCodec.MaxPayloadBytes)
                .ToArrayAsync(token);
        RequireScope(context, token);
        var result = new Dictionary<Guid, Loaded>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            var request = byId[row.RevisionId];
            if (!PayloadMatches(request, row.PayloadHash, row.Payload)
                || CampaignRewardSnapshotCodec.Decode(row) is not { } terms || !Matches(request, terms)) continue;
            RewardCachePayload? payload = null;
            if (request.Key is CacheKey key)
                payload = new(key.Value, row.RevisionId, row.CampaignId, row.TermsFingerprint,
                    row.Format, row.Algorithm, row.PayloadHash, row.Payload);
            result.Add(row.RevisionId, new(new(terms, row.PayloadHash, request.PayloadBytes), payload));
        }
        RequireScope(context, token);
        return result;
    }

    private static RewardSnapshotRead? Decode(Request request, RewardCachePayload? payload) =>
        payload is not null && request.Key is CacheKey key && key.Value == payload.CacheIdentity
        && PayloadMatches(request, payload.PayloadHash, payload.Payload)
        && CampaignRewardSnapshotCodec.Decode(payload.ToRow()) is { } terms && Matches(request, terms)
            ? new(terms, payload.PayloadHash, request.PayloadBytes) : null;

    private static bool PayloadMatches(Request request, string hash, string payload) =>
        hash == request.PayloadHash && payload is not null && payload.Length <= request.PayloadBytes
        && Encoding.UTF8.GetByteCount(payload) == request.PayloadBytes;

    private static bool Matches(Request request, CampaignRewardSnapshotTerms terms) =>
        terms.RevisionId == request.Decision.RevisionId && terms.CampaignId == request.Decision.CampaignId
        && terms.SellerPartyId == request.Decision.CampaignSellerId && terms.TermsFingerprint == request.Decision.TermsFingerprint
        && terms.PromotionId == request.Decision.PromotionId && terms.PromotionVersionId == request.Decision.VersionId
        && terms.RuleVersion == request.Decision.RuleVersion && terms.Document.Currency == request.Currency;
}
