using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;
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
    private sealed record Request(EligibilityDecision Decision, string Currency, CacheKey? Key);
    private sealed record Claimed(Request Request, TaskCompletionSource<RewardCachePayload?>? Slot);
    private sealed record Loaded(RewardSnapshotRead Read, RewardCachePayload? Payload);

    // Only positive, server-prepared S12 candidates can enter the version-bound reader.
    internal async Task<IReadOnlyDictionary<Guid, RewardSnapshotRead>> ReadAsync(PreparedCartEligibility prepared,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        if (!ReferenceEquals(context, prepared.Context) || prepared.Batches.Any(b => !ReferenceEquals(context, b.Context)
            || b.Market != prepared.Cart.Market))
            throw new InvalidOperationException("Commerce changed before reward snapshot loading.");
        var channel = prepared.Cart.Channel.ToString();
        var enabled = cache is not null && keys is not null && settings is { Enabled: true };
        var requests = prepared.Batches.SelectMany(b => b.Decisions.Where(IsRewardCandidate)
                .Select(d => new Request(d, b.Currency, enabled
                    ? CampaignEligibilitySnapshotReader.TryImmutableKey(
                        new(d.RevisionId, d.PromotionId!.Value, d.VersionId!.Value, d.RuleVersion!.Value),
                        d.CampaignId, d.CampaignSellerId, d.TermsFingerprint, context, b.Market, b.Currency, channel,
                        keys!, "promotion-reward", "snapshot", CampaignRewardSnapshotCodec.Format,
                        CampaignRewardSnapshotCodec.Algorithm) : null)))
            .GroupBy(x => x.Decision.RevisionId)
            // Each revision must correspond to one exact candidate in one currency of this cart.
            .Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        var output = new Dictionary<Guid, RewardSnapshotRead>();
        for (var start = 0; start < requests.Length;)
        {
            token.ThrowIfCancellationRequested();
            // Bound temporary peak too, using the per-payload codec ceiling, not a fixed 200 x 4MB.
            var take = (int)Math.Clamp(budget.RemainingSnapshotBytes / CampaignRewardSnapshotCodec.MaxPayloadBytes, 1L, 200L);
            var chunk = requests.Skip(start).Take(take).ToArray();
            start += chunk.Length;
            if (!enabled)
            {
                foreach (var item in await ReadDbAsync(chunk, token)) output.Add(item.Key, item.Value.Read);
            }
            else await ReadCachedAsync(chunk, output, token);
            foreach (var request in chunk)
                if (output.TryGetValue(request.Decision.RevisionId, out var read)) budget.ChargePayload(read.PayloadBytes);
        }
        if (!ReferenceEquals(context, commerce.Current))
            throw new InvalidOperationException("Commerce changed during reward snapshot loading.");
        return output;
    }

    internal static bool IsRewardCandidate(EligibilityDecision d) =>
        d.Eligible == true && d.RuleCount == 1 && d.ContextId != Guid.Empty && d.CampaignId != Guid.Empty
        && d.RevisionId != Guid.Empty && d.PromotionId is Guid promotion && promotion != Guid.Empty
        && d.VersionId is Guid version && version != Guid.Empty && d.RuleVersion > 0
        && d.Lines.Count > 0 && d.Lines.Distinct().Count() == d.Lines.Count
        && d.Purchases.Count == d.Lines.Count && d.Purchases.Select(p => p.LineId).ToHashSet().SetEquals(d.Lines)
        && d.Purchases.All(p => p.HasValidIdentity && (d.CampaignSellerId is null || p.SellerId == d.CampaignSellerId));

    private async Task ReadCachedAsync(Request[] requests, Dictionary<Guid, RewardSnapshotRead> output,
        CancellationToken token)
    {
        var cacheKeys = requests.Where(r => r.Key.HasValue).Select(r => r.Key!.Value).ToArray();
        var hits = cacheKeys.Length == 0 ? new Dictionary<CacheKey, RewardCachePayload?>()
            : await cache!.GetManyAsync<RewardCachePayload>(cacheKeys, token);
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
            var policies = owners.Where(o => o.Request.Key.HasValue).ToDictionary(o => o.Request.Key!.Value,
                _ => CachePolicy.Expiring(TimeSpan.FromTicks(Math.Max(1L,
                    (long)(settings!.AbsoluteExpiration.Ticks * (1.0 - Random.Shared.NextDouble() * 0.1))))));
            var fences = policies.Count == 0 ? new Dictionary<CacheKey, CacheWriteFence>()
                : await cache!.CaptureWriteFencesAsync(policies.Select(p => new CacheWriteIntent(p.Key, p.Value)).ToArray(), token);
            var loaded = await ReadDbAsync(owners.Select(o => o.Request).ToArray(), token);
            var writes = new List<CacheBatchWrite<RewardCachePayload>>();
            foreach (var owner in owners)
            {
                var read = loaded.GetValueOrDefault(owner.Request.Decision.RevisionId);
                if (read is not null) output.Add(owner.Request.Decision.RevisionId, read.Read);
                if (owner.Slot is { } slot)
                {
                    if (read is not null && read.Payload is null) slot.TrySetCanceled();
                    else slot.TrySetResult(read?.Payload);
                }
                if (read?.Payload is { } payload && owner.Request.Key is CacheKey key && fences.TryGetValue(key, out var fence))
                    writes.Add(new(key, payload, policies[key], fence));
            }
            if (writes.Count > 0) await cache!.SetManyAsync(writes, token);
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
                var payload = await waiter.Slot!.Task.WaitAsync(token);
                if (payload is null) continue;
                if (Decode(waiter.Request, payload) is { } read) output.Add(waiter.Request.Decision.RevisionId, read);
                else reload.Add(waiter.Request with { Key = null });
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && waiter.Slot!.Task.IsCanceled)
            {
                reload.Add(waiter.Request with { Key = null });
            }
        }
        foreach (var read in await ReadDbAsync(reload, token)) output.Add(read.Key, read.Value.Read);
    }

    private async Task<Dictionary<Guid, Loaded>> ReadDbAsync(IReadOnlyCollection<Request> requests, CancellationToken token)
    {
        if (requests.Count == 0) return [];
        var byId = requests.ToDictionary(r => r.Decision.RevisionId);
        var ids = byId.Keys.ToArray();
        var rows = await db.Set<CampaignRewardSnapshot>().AsNoTracking()
            .Where(r => ids.Contains(r.RevisionId) && r.Payload.Length <= CampaignRewardSnapshotCodec.MaxPayloadBytes)
            .ToArrayAsync(token);
        var result = new Dictionary<Guid, Loaded>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            var request = byId[row.RevisionId];
            if (CampaignRewardSnapshotCodec.Decode(row) is not { } terms || !Matches(request, terms)) continue;
            RewardCachePayload? payload = null;
            if (request.Key is CacheKey key && settings is { MaxEntryBytes: > 0 }
                && Encoding.UTF8.GetByteCount(row.Payload) < settings.MaxEntryBytes)
                payload = new(key.Value, row.RevisionId, row.CampaignId, row.TermsFingerprint,
                    row.Format, row.Algorithm, row.PayloadHash, row.Payload);
            result.Add(row.RevisionId, new(new(terms, row.PayloadHash, Encoding.UTF8.GetByteCount(row.Payload)), payload));
        }
        return result;
    }

    private static RewardSnapshotRead? Decode(Request request, RewardCachePayload? payload) =>
        payload is not null && request.Key is CacheKey key && key.Value == payload.CacheIdentity
        && CampaignRewardSnapshotCodec.Decode(payload.ToRow()) is { } terms && Matches(request, terms)
            ? new(terms, payload.PayloadHash, Encoding.UTF8.GetByteCount(payload.Payload)) : null;

    private static bool Matches(Request request, CampaignRewardSnapshotTerms terms) =>
        terms.RevisionId == request.Decision.RevisionId && terms.CampaignId == request.Decision.CampaignId
        && terms.SellerPartyId == request.Decision.CampaignSellerId && terms.TermsFingerprint == request.Decision.TermsFingerprint
        && terms.PromotionId == request.Decision.PromotionId && terms.PromotionVersionId == request.Decision.VersionId
        && terms.RuleVersion == request.Decision.RuleVersion && terms.Document.Currency == request.Currency;
}
