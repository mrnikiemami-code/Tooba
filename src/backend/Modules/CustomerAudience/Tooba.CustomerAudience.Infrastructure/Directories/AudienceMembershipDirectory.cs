using Microsoft.EntityFrameworkCore;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>پاسخ عضویت محدود برای ارزیابی Promotion؛ بدون بارگذاری جمعیت یا دسترسی به schema خارجی.</summary>
public sealed class AudienceMembershipDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard)
    : ICustomerAudienceMembershipEligibility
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
}
