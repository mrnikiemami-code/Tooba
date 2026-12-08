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
        CancellationToken token)
    {
        guard.Require(scope, kind);
        if (referenceId == Guid.Empty || customerUserId == Guid.Empty) return false;
        var tenant = scope.TenantId ?? "";
        var seller = scope.SellerPartyId ?? Guid.Empty;
        var active = await db.Masters.AsNoTracking().AnyAsync(x => x.Id == referenceId && x.TenantKey == tenant
            && x.Market == scope.Market && x.SellerKey == seller && x.Kind == kind && x.IsActive, token);
        if (!active) return false;
        return await db.Set<AudienceAssignmentPeriod>().AsNoTracking().AnyAsync(x => x.ReferenceId == referenceId
            && x.TenantKey == tenant && x.Market == scope.Market && x.SellerKey == seller && x.Kind == kind
            && x.CustomerUserId == customerUserId && x.To == null, token);
    }
}
