using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Infrastructure.Persistence;
using Tooba.Cart.Infrastructure.Security;
using DomainStatus = Tooba.Cart.Domain.ValueObjects.CartStatus;
using DomainAccess = Tooba.Cart.Domain.ValueObjects.CartAccessKind;

namespace Tooba.Cart.Infrastructure.Directories;

/// <summary>خواندن دسته‌ای خطوط خرید از schema سبد؛ بدون تغییر قیمت، رزرو، نسخه یا وضعیت.</summary>
public sealed class CartEligibilitySnapshotReader(CartDbContext db, IClock clock) : ICartEligibilitySnapshotReader
{
    /// <inheritdoc />
    public async Task<CartEligibilitySnapshot?> ReadAsync(Guid cartId, CartAccess access, CancellationToken token)
    {
        if (cartId == Guid.Empty) return null;
        var cart = await db.Carts.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.CartId == cartId, token);
        if (cart is null) return null;
        CartAccessGuard.EnsureAccess(cart, access);
        if (cart.Status != DomainStatus.Active || cart.ExpiresAt is { } expiry && expiry <= clock.UtcNow)
            return null;
        if (cart.AccessKind == DomainAccess.Authenticated && (cart.OwnerUserId is null || cart.OwnerUserId == Guid.Empty))
            return null;
        if (cart.AccessKind != DomainAccess.Authenticated && cart.AccessKind != DomainAccess.Guest)
            return null;
        return new(cart.CartId, cart.Version,
            cart.AccessKind == DomainAccess.Authenticated ? cart.OwnerUserId : null,
            cart.Market, cart.Channel, cart.Lines.OrderBy(x => x.LineId)
                .Select(x => new CartEligibilityLine(x.LineId, x.OfferId, x.CatalogVariantId,
                    x.SellerPartyId, x.Quantity, x.QuotedCurrency, x.MerchandisingCampaignId)).ToArray())
        {
            // The current Cart model persists only Offer lines. Never infer a bundle from components.
            BundleLines = []
        };
    }
}
