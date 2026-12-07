using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>کنترل محدوده ارسالی در برابر زمینه معتبر دیتابیس و بازار؛ جایگزین مجوز عامل نیست.</summary>
public sealed class AudienceScopeGuard(ICurrentCommerceContext commerce, ICurrentStoreCommerceContext store)
{
    /// <summary>عدم تطابق tenant، edition یا بازار با زمینه جاری را رد می‌کند.</summary>
    public void Require(AudienceScope scope, AudienceReferenceKind kind)
    {
        AudienceMaster.RequireScope(scope, kind);
        var current = commerce.Current;
        var market = store.Current;
        if (current is null || market is null || market.Market != scope.Market
            || (market.AllowedMarkets is { } allowed && !allowed.Contains(scope.Market, StringComparer.Ordinal)))
            throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);

        if (current.Edition.Edition == ToobaEdition.SingleStore)
        {
            if (current.Tenant is not { Status: TenantStatus.Active } tenant
                || string.IsNullOrWhiteSpace(tenant.TenantId.Value)
                || scope.TenantId != tenant.TenantId.Value || scope.SellerPartyId.HasValue)
                throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
        }
        else if (current.Edition.Edition != ToobaEdition.Marketplace || current.Tenant is not null || scope.TenantId is not null)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
    }
}
