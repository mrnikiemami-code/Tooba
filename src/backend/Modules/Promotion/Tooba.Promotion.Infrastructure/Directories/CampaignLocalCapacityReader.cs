using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only local economic facts for the canonical potential buckets of already-authorized
// candidates. No request DTO, cap approval, customer/calendar verification or economic grant.
internal sealed record CampaignLocalCapacityRequest(Guid RevisionId, CampaignSelectedMovementIdentity Identity,
    int Scale, DateTimeOffset? WindowEnd = null, CampaignCapacityCalendarApproval? Calendar = null);

internal sealed record CampaignLocalCapacityFact(string BucketKey, CampaignLocalCapacityRequest Request,
    CampaignClaimBucketBalance? Balance, long? AvailableUnits, CampaignAcceptedProof? BalanceProof,
    CampaignCapacityInitializationProof? Initialization, CampaignAcceptedProof? InitializationStamp,
    DateTimeOffset ValidUntil);

internal static class CampaignLocalCapacityReader
{
    private const int QueryBatchSize = 500;
    private sealed record Input(CampaignLocalCapacityRequest Request, CampaignLocalEconomicPublication Publication,
        DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

    // Called ONLY by CampaignEconomicPublicationReader inside its primary repeatable-read
    // snapshot after verifying generation, current policy, revocation, publication and definition.
    internal static async Task<IReadOnlyList<CampaignLocalCapacityFact>?> ReadAsync(PromotionDbContext db,
        CampaignPolicyScope scope, CampaignCompositionPolicySnapshot policy,
        IReadOnlyList<CampaignLocalEconomicPublication> publications, IReadOnlyList<CampaignLocalCapacityRequest> requests,
        DateTimeOffset now, CampaignRewardWorkBudget budget, Func<bool> sameScope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction;
        if (tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.RepeatableRead || !sameScope())
            return null;
        budget.ChargeWork((long)publications.Count + requests.Count);
        budget.ChargePayload(160L * requests.Count);
        var byCampaign = new Dictionary<Guid, CampaignLocalEconomicPublication>();
        foreach (var p in publications)
            if (!byCampaign.TryAdd(p.Identity.CampaignId, p)) return null;
        var inputs = new Dictionary<string, Input>(StringComparer.Ordinal);
        var expectedCount = requests.Count;
        foreach (var request in requests)
        {
            token.ThrowIfCancellationRequested();
            if (inputs.Count >= expectedCount) return null;
            if (request?.Identity is not { } identity || !byCampaign.TryGetValue(identity.CampaignId, out var publication)
                || publication.Identity.RevisionId != request.RevisionId || publication.ValidFrom is not DateTimeOffset validFrom
                || CampaignCapacityBucketKey.Create(identity) is not string key
                || !CampaignCapacityBucketKey.Matches(identity, key, request.Scale)
                || !MatchesDefinition(request, publication.Definition, scope, policy, now)) return null;
            var from = Max(validFrom, policy.EffectiveFrom);
            var until = Min(publication.ValidUntil, policy.EffectiveTo);
            if (request.Calendar is { } calendar)
            {
                from = Max(from, calendar.ValidFrom);
                until = Min(until, calendar.ValidUntil);
            }
            if (request.WindowEnd is DateTimeOffset end) until = Min(until, end);
            if (from > now || until <= now || from.UtcTicks % 10 != 0 || until.UtcTicks % 10 != 0
                || !inputs.TryAdd(key, new(request, publication, from, until))) return null;
            budget.ChargePayload(4L * key.Length);
        }
        if (inputs.Count != expectedCount) return null;
        var rows = new Dictionary<string, PromotionCapacityRow>(StringComparer.Ordinal);
        foreach (var batch in inputs.Chunk(QueryBatchSize))
        {
            token.ThrowIfCancellationRequested();
            if (!sameScope() || !ReferenceEquals(tx, db.Database.CurrentTransaction)) return null;
            var ids = batch.Select(x => x.Value.Request.Identity.CampaignId).ToArray();
            var keys = batch.Select(x => x.Key).ToArray();
            // Exact PK pairs, one bounded query per batch, independent of movement count.
            // No journal scan: M1's deletion/no-truncate guards and immutable demand/movement
            // FKs make a missing capacity PK a never-used key in this primary snapshot.
            var found = await db.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
                SELECT p.* FROM unnest(CAST({ids} AS uuid[]), CAST({keys} AS text[])) AS x(campaign_id, bucket_key)
                JOIN promotion.promotion_capacity p ON p.campaign_id = x.campaign_id AND p.bucket_key = x.bucket_key
                """).AsNoTracking().ToArrayAsync(token);
            if (found.Length > batch.Length || !sameScope()) return null;
            budget.ChargeWork(found.Length);
            foreach (var row in found)
                if (!rows.TryAdd(row.BucketKey, row)) return null;
        }

        var result = new List<CampaignLocalCapacityFact>(inputs.Count);
        foreach (var (key, input) in inputs)
        {
            token.ThrowIfCancellationRequested();
            var request = input.Request;
            var p = input.Publication;
            CampaignClaimBucketBalance? balance = null;
            CampaignAcceptedProof? balanceProof = null;
            long? available = null;
            if (rows.Remove(key, out var row))
            {
                var identity = new CampaignSelectedMovementIdentity((CampaignSelectedMovementKind)row.Kind,
                    row.CampaignId, row.Currency, row.FunderRole, row.ProviderId, row.CustomerId, row.Period, row.WindowStart);
                if (identity != request.Identity || row.Scale != request.Scale || row.WindowEnd != request.WindowEnd
                    || row.DefinitionVersion != p.DefinitionVersion) return null;
                balance = new(row.BucketKey, identity, row.Scale, row.LimitMode,
                    row.EffectiveLimitUnits, row.Reserved, row.Consumed, row.Version);
                if (!CampaignClaimLifecycle.TryAvailable(balance, out available)) return null;
                var reference = Reference("tooba.promotion.capacity-balance.v1", scope, policy, input, key, row.Version, budget, token);
                balanceProof = new(CampaignAcceptedProofKind.Capacity, "claim:" + key, reference,
                    row.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), input.ValidFrom, input.ValidUntil);
            }
            CampaignCapacityInitializationProof? initialization = null;
            CampaignAcceptedProof? initializationStamp = null;
            // If another reserve initialized a nonwinner but never moved it, the same
            // proof can be reproduced. Existing limits MUST still be taken from that row.
            // For actual absence, no cap, available quantity or unlimited mode is invented.
            if (balance is null || balance.Version == 1 && balance.Reserved == 0 && balance.Consumed == 0)
            {
                var reference = Reference("tooba.promotion.capacity-initialization.v1", scope, policy, input, key, p.DefinitionVersion, budget, token);
                initialization = new(scope, policy.Identity, p.Identity.CampaignId, p.Identity.RevisionId,
                    p.DefinitionVersion, p.DefinitionHash, key, p.DefinitionVersion, reference, input.ValidFrom, input.ValidUntil);
                initializationStamp = new(CampaignAcceptedProofKind.CapacityInitialization, "claim:" + key, reference,
                    p.DefinitionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), input.ValidFrom, input.ValidUntil);
            }
            result.Add(new(key, request, balance, available, balanceProof, initialization, initializationStamp, input.ValidUntil));
        }
        return rows.Count == 0 && sameScope() && ReferenceEquals(tx, db.Database.CurrentTransaction)
            ? result.AsReadOnly() : null;
    }

    private static bool MatchesDefinition(CampaignLocalCapacityRequest request, CampaignCapacityDefinition definition,
        CampaignPolicyScope scope, CampaignCompositionPolicySnapshot policy, DateTimeOffset now)
    {
        var k = request.Identity;
        if (k.Kind is CampaignSelectedMovementKind.LifetimeBudget or CampaignSelectedMovementKind.FunderCost)
            return k.Currency == definition.Currency && request.Scale == definition.CurrencyScale
                && request.WindowEnd is null && request.Calendar is null;
        if (k.Kind == CampaignSelectedMovementKind.OrderCount)
            return request.Scale == 0 && request.WindowEnd is null && request.Calendar is null;
        if (k.Kind != CampaignSelectedMovementKind.CustomerCount || request.Scale != 0
            || request.Calendar is not { } c || c.Scope != scope || c.Policy != policy.Identity
            || c.CampaignId != k.CampaignId || c.Period != k.Period || c.Period != definition.CustomerPeriod
            || c.Calendar != definition.Calendar || c.Zone?.Id != definition.ZoneId
            || c.ZoneRulesVersion != definition.ZoneRulesVersion || c.WeekStartsOn != definition.WeekStartsOn
            || c.CampaignStart != definition.CampaignStart)
            return false;
        // Calendar approval came from the owner; do not infer a zone, version, customer
        // identity or campaign end from a request, locale or current-machine clock.
        return CampaignCapacityWindowPolicy.TryResolve(c, now, out var start, out var end)
            && k.WindowStart == start && request.WindowEnd == end;
    }

    private static string Reference(string domain, CampaignPolicyScope scope, CampaignCompositionPolicySnapshot policy,
        Input input, string key, long version, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        using var w = new CampaignCanonicalWriter(domain, budget, token);
        var p = input.Publication;
        w.Scope(scope); w.Number(policy.Version); w.Text(policy.Fingerprint);
        w.Id(p.Identity.CampaignId); w.Id(p.Identity.RevisionId); w.Number(p.Identity.CommercialRevision);
        w.Number(p.Identity.PublicationVersion); w.Number(p.Identity.Epoch); w.Text(p.Identity.TermsFingerprint);
        w.Text(p.Identity.PayloadHash); w.Number(p.DefinitionVersion); w.Text(p.DefinitionHash);
        w.Text(p.DefinitionProofReference); w.Text(p.AdmissionEvidenceHash); w.Text(key);
        w.Number(input.Request.Scale); w.Time(input.Request.WindowEnd); w.Number(version);
        w.Time(input.ValidFrom); w.Time(input.ValidUntil);
        return w.Complete();
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
