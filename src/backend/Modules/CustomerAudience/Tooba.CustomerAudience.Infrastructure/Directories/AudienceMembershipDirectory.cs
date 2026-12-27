using Microsoft.EntityFrameworkCore;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>پاسخ عضویت محدود برای ارزیابی Promotion؛ بدون بارگذاری جمعیت یا دسترسی به schema خارجی.</summary>
public sealed class AudienceMembershipDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard)
    : ICustomerAudienceMembershipEligibility, IAudienceMembershipBatch
{
    /// <inheritdoc />
    public async Task<bool> IsMemberAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
        CancellationToken token) => await ProbeAsync(scope, kind, referenceId, customerUserId, token) == true;

    /// <inheritdoc />
    public async Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
        CancellationToken token)
    {
        guard.Require(scope, kind);
        if (referenceId == Guid.Empty || customerUserId == Guid.Empty) return null;
        var tenant = scope.TenantId ?? "";
        var seller = scope.SellerPartyId ?? Guid.Empty;
        // A single statement distinguishes a valid non-member from a missing/retired reference.
        return await db.Masters.AsNoTracking().Where(x => x.Id == referenceId && x.TenantKey == tenant
            && x.Market == scope.Market && x.SellerKey == seller && x.Kind == kind && x.IsActive)
            .Select(x => (bool?)db.Set<AudienceAssignmentPeriod>().Any(p => p.ReferenceId == x.Id
                && p.TenantKey == tenant && p.Market == scope.Market && p.SellerKey == seller && p.Kind == kind
                && p.CustomerUserId == customerUserId && p.To == null)).SingleOrDefaultAsync(token);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<AudienceProbe, bool?>> ProbeBatchAsync(
        IReadOnlyCollection<AudienceProbe> probes, Guid customerUserId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = probes.Distinct().ToDictionary(p => p, _ => (bool?)null);
        foreach (var pair in result.Keys.Select(p => (p.Scope, p.Kind)).Distinct())
            guard.Require(pair.Scope, pair.Kind);
        if (customerUserId == Guid.Empty || result.Count == 0) return result;

        // The guard pins tenant and market. The exact key check below prevents a
        // cross-product of seller and reference ids from admitting a foreign master.
        var scope = result.Keys.First().Scope;
        var tenant = scope.TenantId ?? "";
        foreach (var chunk in result.Keys.Where(x => x.ReferenceId != Guid.Empty).ToArray().Chunk(200))
        {
            var ids = chunk.Select(x => x.ReferenceId).Distinct().ToArray();
            var sellers = chunk.Select(x => x.Scope.SellerPartyId ?? Guid.Empty).Distinct().ToArray();
            var rows = await db.Masters.AsNoTracking()
                .Where(x => x.TenantKey == tenant && x.Market == scope.Market && x.IsActive
                    && sellers.Contains(x.SellerKey) && ids.Contains(x.Id))
                .Select(x => new
                {
                    x.Id, x.Kind, x.SellerKey,
                    Member = db.Set<AudienceAssignmentPeriod>().Any(p => p.ReferenceId == x.Id
                        && p.TenantKey == tenant && p.Market == scope.Market && p.SellerKey == x.SellerKey
                        && p.Kind == x.Kind && p.CustomerUserId == customerUserId && p.To == null)
                }).ToArrayAsync(token);
            foreach (var row in rows)
            {
                var owner = new AudienceScope(scope.TenantId, scope.Market,
                    row.SellerKey == Guid.Empty ? null : row.SellerKey);
                var key = new AudienceProbe(owner, row.Kind, row.Id);
                if (result.ContainsKey(key)) result[key] = row.Member;
            }
        }
        return result;
    }
}
