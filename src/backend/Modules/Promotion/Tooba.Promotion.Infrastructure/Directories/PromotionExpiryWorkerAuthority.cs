using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Private scoped capability, created only during actual reaper processing of a
/// primary-scanned candidate. Missing HTTP identity or an arbitrary lookup is not authority.
/// The Order producer independently checks the receipt and durably prevents finalization.</summary>
internal sealed class PromotionExpiryWorkerAuthority(ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user) : IOrderPromotionExpiryWorkerAuthority
{
    private OrderPromotionExpiryWorkerProof? active;
    private CommerceContext? context;
    private StoreCommerceContext? store;

    internal IDisposable? Enter(PromotionExpiryCandidate candidate, Guid operation)
    {
        if (active is not null || operation == Guid.Empty || candidate.Version != 1
            || candidate.Target.Subject is not { ActorUserId: Guid actor, CustomerId: Guid customer, GuestBinding: null }
            || actor == Guid.Empty || customer == Guid.Empty || user.IsAuthenticated || user.UserId is not null
            || System.Transactions.Transaction.Current is not null
            || !CampaignEconomicScopeAuthority.Matches(candidate.Target.Scope, commerce.Current, stores.Current))
            return null;
        context = commerce.Current; store = stores.Current;
        var scope = candidate.Target.Scope;
        active = new(new(scope.DeploymentId, scope.Edition.ToString(), scope.TenantId, scope.StoreId, scope.Market),
            new(operation, candidate.CheckoutId, candidate.ClaimId, candidate.OrderIntentId, candidate.Target.CartId),
            actor, customer, candidate.Target.ExpiresAt, candidate.Version);
        return new Lease(this);
    }

    public OrderPromotionExpiryWorkerProof? Read(OrderPromotionTerminalLookup key) =>
        active is { } proof && proof.Lookup == key && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && !user.IsAuthenticated && user.UserId is null && System.Transactions.Transaction.Current is null ? proof : null;

    private sealed class Lease(PromotionExpiryWorkerAuthority owner) : IDisposable
    {
        public void Dispose()
        {
            owner.active = null; owner.context = null; owner.store = null;
        }
    }
}
