using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Cart.Contracts.Errors;
using Tooba.Cart.Domain.Aggregates;
using Tooba.Cart.Infrastructure.Security;
using Tooba.Offer.Contracts.Dtos;
using Xunit;

namespace Tooba.Cart.Tests.Behavior;

public sealed class CartEligibilityAccessTests
{
    [Fact]
    public void Authenticated_cart_requires_its_exact_owner_even_if_guest_secret_is_supplied()
    {
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var cart = ShoppingCart.CreateAuthenticated(Guid.NewGuid(), owner, "IR", "IRR",
            SalesChannel.Marketplace, now, now.AddHours(1));
        CartAccessGuard.EnsureAccess(cart, new CartAccess(owner, null));
        var error = Assert.Throws<SemanticException>(() =>
            CartAccessGuard.EnsureAccess(cart, new CartAccess(Guid.NewGuid(), CartCredentialHasher.CreateSecret())));
        Assert.Equal(CartErrorCodes.AccessDenied, error.Error.Code);
    }

    [Fact]
    public void Guest_cart_requires_the_original_secret_even_for_authenticated_user()
    {
        var secret = CartCredentialHasher.CreateSecret();
        var now = DateTimeOffset.UtcNow;
        var cart = ShoppingCart.CreateGuest(Guid.NewGuid(), CartCredentialHasher.Hash(secret), "IR", "IRR",
            SalesChannel.Marketplace, now, now.AddHours(1));
        CartAccessGuard.EnsureAccess(cart, new CartAccess(null, secret));
        var error = Assert.Throws<SemanticException>(() =>
            CartAccessGuard.EnsureAccess(cart, new CartAccess(Guid.NewGuid(), CartCredentialHasher.CreateSecret())));
        Assert.Equal(CartErrorCodes.GuestInvalid, error.Error.Code);
    }
}
