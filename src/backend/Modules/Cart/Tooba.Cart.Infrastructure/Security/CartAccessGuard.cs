using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Tooba.Cart.Domain.Aggregates;
using Tooba.Cart.Domain.ValueObjects;
using CartContract = Tooba.Cart.Contracts;

namespace Tooba.Cart.Infrastructure.Security;

internal static class CartAccessGuard
{
    internal static void EnsureAccess(ShoppingCart cart, CartContract.CartAccess access)
    {
        if (cart.AccessKind == CartAccessKind.Authenticated)
        {
            if (access.UserId is null || access.UserId != cart.OwnerUserId)
            {
                throw new SemanticException(new SemanticError(CartErrorCodes.AccessDenied));
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(access.GuestSecret)
            || string.IsNullOrWhiteSpace(cart.GuestCredentialHash)
            || !CartCredentialHasher.Matches(access.GuestSecret, cart.GuestCredentialHash))
        {
            throw new SemanticException(new SemanticError(CartErrorCodes.GuestInvalid));
        }
    }
}
