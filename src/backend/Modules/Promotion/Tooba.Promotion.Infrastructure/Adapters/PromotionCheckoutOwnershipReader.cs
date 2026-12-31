using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Fulfillment;
using Tooba.Order.Contracts.Payments;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>Owner proof for recovery, separate from the missing service capability for economic commands.</summary>
internal sealed class PromotionCheckoutOwnershipReader(ICheckoutPaymentAccessReader checkoutAccess,
    ICustomerCheckoutOwnershipReader ownership, ICurrentAuthenticatedUser user,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce) : IPromotionCheckoutOwnershipReader
{
    public async Task RequireOwnedAsync(Guid checkoutId, Guid cartId, string? guestSecret, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var authenticated = user.IsAuthenticated;
        var actor = user.UserId;
        if (checkoutId == Guid.Empty || cartId == Guid.Empty || guestSecret is { Length: > 256 }
            || authenticated != actor.HasValue || actor == Guid.Empty
            || (!authenticated && string.IsNullOrWhiteSpace(guestSecret)))
            throw Unavailable();

        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw Unavailable();
        void RequireUnchanged()
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current)
                || authenticated != user.IsAuthenticated || actor != user.UserId)
                throw Unavailable();
        }

        RequireUnchanged();
        // The guest proof must go through Order's existing ownership policy (which invokes Cart).
        // An authenticated principal never falls back to a supplied guest proof.
        if (!authenticated)
        {
            var access = await checkoutAccess.GetOwnedAsync(checkoutId, cartId, guestSecret, null, token);
            RequireUnchanged();
            if (access is null || access.CheckoutId != checkoutId) throw Unavailable();
        }

        // Fresh AsNoTracking owner bridge: confirm exact checkout/cart pairing and authenticated actor.
        // It returns no economic authorization and the adapter never reads a Promotion claim/receipt.
        var current = await ownership.GetAsync(checkoutId, token);
        RequireUnchanged();
        if (current is null || current.CheckoutId != checkoutId || current.CartId != cartId
            || current.PlacedByUserId == Guid.Empty || (authenticated && current.PlacedByUserId != actor))
            throw Unavailable();
    }

    private static ContractOperationException Unavailable() =>
        new(PromotionErrorCodes.CheckoutV2Unavailable);
}
