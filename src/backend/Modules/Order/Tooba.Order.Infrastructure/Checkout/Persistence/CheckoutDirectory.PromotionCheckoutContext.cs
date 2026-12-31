using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Domain;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

public sealed partial class CheckoutDirectory : IStorefrontPromotionCheckoutContextDirectory
{
    /// <inheritdoc />
    public async Task<Result<StorefrontPromotionCheckoutContext>> ReadPromotionCheckoutContextAsync(Guid cartId,
        CartAccess access, CancellationToken token)
    {
        await _guard.EnsureCanMutateAsync(token);
        var cart = await _carts.GetCartAsync(cartId, access, token)
            ?? throw new ContractOperationException("checkout.cart.missing");
        if (cart.Status != CartStatus.Active) throw new ContractOperationException("checkout.cart.expired");
        var mode = _promotionCheckoutMode.PublicMode;
        string? selectionRevision = null;
        if (_promotionCheckoutMode.UsesV2)
        {
            var draft = await ReadStoredCapturedDraftAsync(cartId, token);
            if (draft is not null && draft.CartVersion == cart.Version && draft.SelectionRevision > 0
                && string.IsNullOrWhiteSpace(draft.SelectionCouponCode) && draft.ShippingGroups.Count > 0
                && draft.ShippingGroups.All(x => x.AcceptedEvidence is not null))
                selectionRevision = draft.SelectionRevision.ToString(CultureInfo.InvariantCulture);
            var current = await _carts.GetCartAsync(cartId, access, token);
            if (current is null || current.Status != CartStatus.Active || current.Version != cart.Version)
                throw new ContractOperationException("checkout.version.conflict");
        }
        return Result.Success(new StorefrontPromotionCheckoutContext(cartId, cart.Version, mode, selectionRevision));
    }

    // Schema-zero callers cannot opt out of the server's selected workflow, including direct
    // in-process submits. Existing checkout-id based read/recovery does not enter this path.
    private void EnsureLegacyOnlineCheckout(SubmitCheckoutCommand command)
    {
        if (command.Mode == OrderMode.OnlinePurchase && !_promotionCheckoutMode.AllowsLegacy)
            throw new ContractOperationException("checkout.rejected");
    }
}
