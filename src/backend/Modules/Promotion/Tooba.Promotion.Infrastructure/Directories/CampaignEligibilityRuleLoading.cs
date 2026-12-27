using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record EligibilityRuleIdentity(Guid RevisionId, Guid PromotionId, Guid PromotionVersionId, int VersionNumber);

// Only immutable typed operands and metadata. No EF entity, member IDs, audience, prices or eligibility result.
internal sealed record EligibilityRulePayload(int Format, int Evaluator, string CacheIdentity, Guid CampaignId,
    Guid RevisionId, Guid PromotionId, Guid PromotionVersionId, int VersionNumber, string TermsFingerprint,
    string ContentChecksum, EligibilityRuleDecoder.Document Document);

internal sealed partial class CampaignEligibilitySnapshotReader
{
    private const int PayloadFormat = 1;
    private const int EvaluatorVersion = 2;
    private sealed record RuleRequest(EligibilityRuleIdentity Rule, Guid CampaignId, string Fingerprint, CacheKey? Key);
    private sealed record RuleRead(FrozenRule? Decoded, EligibilityRulePayload? Payload);
    private sealed record Claimed(RuleRequest Request, TaskCompletionSource<EligibilityRulePayload?>? Slot);

    private async Task<IReadOnlyDictionary<(Guid Revision, Guid Promotion), FrozenRule?>> ReadFrozenRulesAsync(
        IReadOnlyList<EligibilityRuleIdentity> rules, IReadOnlyDictionary<Guid, CampaignContractRevision> revisions,
        IReadOnlyDictionary<Guid, EligibilityHeader> headers, CommerceContext context,
        string market, string currency, string channel, CancellationToken token)
    {
        RequireCurrentScope(context, token);
        var output = new Dictionary<(Guid, Guid), FrozenRule?>();
        var useCache = cacheSettings is { Enabled: true } && cache is not null && cacheKeys is not null;
        // Rejected header identity/count is still reported by ReadCoreAsync, without trusting cached content.
        var counts = rules.GroupBy(r => r.RevisionId).ToDictionary(g => g.Key, g => g.Count());
        var requests = rules.Where(r => revisions.ContainsKey(r.RevisionId)
                && headers.TryGetValue(r.RevisionId, out var header) && header.RuleCount == counts[r.RevisionId]
                && header.TermsFingerprint == revisions[r.RevisionId].TermsFingerprint)
            .Select(r =>
            {
                var revision = revisions[r.RevisionId];
                return new RuleRequest(r, revision.CampaignId, revision.TermsFingerprint,
                    useCache ? TryKey(r, revision, context, market, currency, channel, cacheKeys!) : null);
            }).ToArray();

        if (!useCache)
        {
            // None and an adapter without batch perform exactly one set-based DB read, without serialization/coordination.
            var direct = await ReadRulesFromDbAsync(requests, context, token);
            RequireCurrentScope(context, token);
            foreach (var request in requests) output[Identity(request)] = direct.GetValueOrDefault(Identity(request))?.Decoded;
            return output;
        }

        var requestedKeys = requests.Where(r => r.Key.HasValue).Select(r => r.Key!.Value).Distinct().ToArray();
        IReadOnlyDictionary<CacheKey, EligibilityRulePayload?> hits = requestedKeys.Length == 0
            ? new Dictionary<CacheKey, EligibilityRulePayload?>()
            : await cache!.GetManyAsync<EligibilityRulePayload>(requestedKeys, token);
        RequireCurrentScope(context, token);
        var misses = new List<RuleRequest>();
        foreach (var request in requests)
        {
            if (request.Key is CacheKey key && hits.TryGetValue(key, out var hit)
                && DecodeHit(request, hit) is { } decoded)
                output[Identity(request)] = decoded;
            else misses.Add(request);
        }

        while (misses.Count > 0)
        {
            RequireCurrentScope(context, token);
            var owners = new List<Claimed>();
            var waiters = new List<Claimed>();
            foreach (var request in misses)
            {
                if (request.Key is CacheKey key && cacheSettings!.StampedeProtection && coordinator is not null)
                {
                    var (slot, owner) = coordinator.Claim(key);
                    (owner ? owners : waiters).Add(new(request, slot));
                }
                else owners.Add(new(request, null));
            }

            if (owners.Count > 0)
            {
                try
                {
                    var policies = owners.Where(o => o.Request.Key.HasValue).ToDictionary(o => o.Request.Key!.Value,
                        _ => CachePolicy.Expiring(TimeSpan.FromTicks(Math.Max(1L,
                            (long)(cacheSettings!.AbsoluteExpiration.Ticks * (1.0 - Random.Shared.NextDouble() * 0.1))))));
                    // Fence BEFORE source read; a later invalidation cannot admit the delayed response.
                    var fences = policies.Count == 0 ? new Dictionary<CacheKey, CacheWriteFence>() :
                        await cache!.CaptureWriteFencesAsync(policies.Select(p => new CacheWriteIntent(p.Key, p.Value)).ToArray(), token);
                    RequireCurrentScope(context, token);
                    var fromDb = await ReadRulesFromDbAsync(owners.Select(o => o.Request).ToArray(), context, token);
                    RequireCurrentScope(context, token);
                    var writes = new List<CacheBatchWrite<EligibilityRulePayload>>();
                    foreach (var owner in owners)
                    {
                        var request = owner.Request;
                        var loaded = fromDb.GetValueOrDefault(Identity(request));
                        output[Identity(request)] = loaded?.Decoded;
                        if (owner.Slot is { } slot)
                        {
                            if (loaded?.Decoded is not null && loaded.Payload is null && request.Key is CacheKey failedKey)
                            {
                                // Serialization is not business failure. Release waiters to read their own DB batch.
                                coordinator!.Release(failedKey, slot);
                                slot.TrySetCanceled();
                            }
                            else slot.TrySetResult(loaded?.Payload);
                        }
                        if (request.Key is CacheKey key && loaded?.Payload is { } payload && fences.TryGetValue(key, out var fence))
                            writes.Add(new(key, payload, policies[key], fence));
                    }
                    // Publish every owner BEFORE writing or waiting for other keys (no overlapping-batch deadlock).
                    RequireCurrentScope(context, token);
                    if (writes.Count > 0) await cache!.SetManyAsync(writes, token);
                    RequireCurrentScope(context, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    foreach (var owner in owners)
                        if (owner.Slot is { } slot && owner.Request.Key is CacheKey key)
                        {
                            coordinator!.Release(key, slot);
                            slot.TrySetCanceled(token);
                        }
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
                        if (owner.Slot is { } slot && owner.Request.Key is CacheKey key)
                            coordinator!.Release(key, slot);
                }
            }

            // Only a canceled leader is retried; DB faults propagate, and cancellation of one waiter never cancels the leader.
            misses = new List<RuleRequest>();
            foreach (var waiter in waiters)
            {
                try
                {
                    RequireCurrentScope(context, token);
                    var payload = await waiter.Slot!.Task.WaitAsync(token);
                    RequireCurrentScope(context, token);
                    if (payload is null) output[Identity(waiter.Request)] = null;
                    else if (DecodeHit(waiter.Request, payload) is { } decoded)
                        output[Identity(waiter.Request)] = decoded;
                    else misses.Add(waiter.Request with { Key = null }); // Unexpected identity: reload directly, never trust.
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && waiter.Slot!.Task.IsCanceled)
                {
                    misses.Add(waiter.Request with { Key = null });
                }
            }
        }
        RequireCurrentScope(context, token);
        return output;
    }

    private async Task<Dictionary<(Guid, Guid), RuleRead>> ReadRulesFromDbAsync(
        IReadOnlyList<RuleRequest> requests, CommerceContext context, CancellationToken token)
    {
        RequireCurrentScope(context, token);
        if (requests.Count == 0) return [];
        var lookup = requests.ToDictionary(Identity);
        var ids = requests.Select(r => r.Rule.RevisionId).Distinct().ToArray();
        var promotions = requests.Select(r => r.Rule.PromotionId).Distinct().ToArray();
        var versions = requests.Select(r => r.Rule.PromotionVersionId).Distinct().ToArray();
        var rows = await db.Set<EligibilityRule>().AsNoTracking().Where(r => ids.Contains(r.RevisionId)
                && promotions.Contains(r.PromotionId) && versions.Contains(r.PromotionVersionId)).ToArrayAsync(token);
        RequireCurrentScope(context, token);
        var result = new Dictionary<(Guid, Guid), RuleRead>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (!lookup.TryGetValue((row.RevisionId, row.PromotionId), out var request)
                || row.PromotionVersionId != request.Rule.PromotionVersionId || row.VersionNumber != request.Rule.VersionNumber) continue;
            var doc = EligibilityRuleDecoder.Parse(row.Payload);
            var decoded = EligibilityRuleDecoder.Decode(row.PromotionVersionId, doc);
            if (decoded is null || doc is null) continue;
            // DTO is immutable and freshly verified; None never serializes for a cache.
            EligibilityRulePayload? payload = null;
            if (request.Key is CacheKey key)
            {
                try
                {
                    payload = new(PayloadFormat, EvaluatorVersion, key.Value, request.CampaignId, row.RevisionId, row.PromotionId,
                        row.PromotionVersionId, row.VersionNumber, request.Fingerprint, Checksum(doc), doc);
                }
                catch (JsonException) { payload = null; }
                catch (NotSupportedException) { payload = null; }
            }
            result.Add(Identity(request), new(decoded, payload));
        }
        RequireCurrentScope(context, token);
        return result;
    }

    private static FrozenRule? DecodeHit(RuleRequest expected, EligibilityRulePayload? payload)
    {
        if (payload is null || payload.Format != PayloadFormat || payload.Evaluator != EvaluatorVersion
            || expected.Key is not CacheKey key || payload.CacheIdentity != key.Value
            || payload.CampaignId != expected.CampaignId || payload.RevisionId != expected.Rule.RevisionId
            || payload.PromotionId != expected.Rule.PromotionId || payload.PromotionVersionId != expected.Rule.PromotionVersionId
            || payload.VersionNumber != expected.Rule.VersionNumber || payload.TermsFingerprint != expected.Fingerprint
            || payload.Document is null) return null;
        // Checksum detects accidental payload corruption, not a substitute for trusted cache infrastructure or DB authority.
        var decoded = EligibilityRuleDecoder.Decode(payload.PromotionVersionId, payload.Document);
        if (decoded is null) return null;
        try { return Checksum(payload.Document) == payload.ContentChecksum ? decoded : null; }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static string Checksum(EligibilityRuleDecoder.Document doc) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(doc)));

    private static (Guid, Guid) Identity(RuleRequest request) => (request.Rule.RevisionId, request.Rule.PromotionId);

    internal static CacheKey? TryKey(EligibilityRuleIdentity rule, CampaignContractRevision revision,
        CommerceContext context, string market, string currency, string channel, ICacheKeyBuilder builder)
    {
        if (rule.RevisionId != revision.RevisionId) return null;
        return TryImmutableKey(rule, revision.CampaignId, revision.SellerPartyId, revision.TermsFingerprint,
            context, market, currency, channel, builder, "promotion-eligibility", "rule", PayloadFormat, EvaluatorVersion);
    }

    internal static CacheKey? TryImmutableKey(EligibilityRuleIdentity rule, Guid campaignId, Guid? sellerId,
        string fingerprint, CommerceContext context, string market, string currency, string channel,
        ICacheKeyBuilder builder, string cacheNamespace, string resourceType, int format, int evaluator)
    {
        if (rule.RevisionId == Guid.Empty || rule.PromotionId == Guid.Empty || rule.PromotionVersionId == Guid.Empty
            || campaignId == Guid.Empty || sellerId == Guid.Empty || rule.VersionNumber < 1
            || fingerprint.Length != 64 || fingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            || string.IsNullOrWhiteSpace(context.Edition.DeploymentId) || string.IsNullOrWhiteSpace(context.DatabaseConnectionReference.Value)
            || string.IsNullOrWhiteSpace(market) || currency is not { Length: 3 } || currency.Any(c => c is < 'A' or > 'Z') || string.IsNullOrWhiteSpace(channel)) return null;
        var single = context.Edition.Edition == ToobaEdition.SingleStore;
        if (single ? context.Tenant is not { Status: TenantStatus.Active } tenant
            || tenant.ConnectionReference != context.DatabaseConnectionReference || string.IsNullOrWhiteSpace(tenant.TenantId.Value)
            : context.Edition.Edition != ToobaEdition.Marketplace || context.Tenant is not null) return null;
        // Hash the database connection REFERENCE and exact scope dimensions. Never use the connection secret.
        var boundary = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            context.Edition.DeploymentId, Database = context.DatabaseConnectionReference.Value, market, currency, channel
        }))));
        try
        {
            return builder.Build(new CacheKeyParts
            {
                Namespace = cacheNamespace, ResourceType = resourceType,
                ResourceId = $"{campaignId:N}/{rule.RevisionId:N}/{rule.PromotionId:N}/{rule.PromotionVersionId:N}",
                Edition = context.Edition.Edition, DeploymentId = context.Edition.DeploymentId,
                TenantScoped = single, TenantId = single ? context.Tenant!.TenantId.Value : null,
                Market = market, Currency = currency,
                AuthorizationScope = $"{(sellerId is Guid seller ? seller.ToString("N") : "platform")}/{channel}/{boundary}",
                Version = $"{fingerprint}/r{rule.VersionNumber}/f{format}/e{evaluator}"
            });
        }
        catch (InvalidOperationException) { return null; }
    }
}
