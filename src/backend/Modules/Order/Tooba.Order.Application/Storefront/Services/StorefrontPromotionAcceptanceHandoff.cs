using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Payment.Contracts.Storefront;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Application.Storefront.Services;

/// <summary>
/// The S16 durable checkout continuation is a separate owner capability. Its absence must never
/// create an orphan reserve or a fake order. No implementation is registered by S15.
/// </summary>
public interface IStorefrontPromotionCheckoutContinuation
{
    /// <summary>Verifies readiness of the exact durable checkout/recovery path before a reserve can be attempted.</summary>
    Task<bool> CanContinueAsync(OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token);

    /// <summary>Continues a verified negative quote through the exact V2 Order lifecycle, with no Promotion claim.</summary>
    Task<StorefrontStartPaymentResult> ContinueWithoutPromotionAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token);

    /// <summary>Recovers a preexisting exact negative-quote checkout. Null means no matching durable operation.</summary>
    Task<StorefrontStartPaymentResult?> TryResumeWithoutPromotionAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionReserveLookup key, CancellationToken token);

    /// <summary>Verifies that the primary accepted operation can be recovered without a fresh quote or new claim.</summary>
    Task<bool> CanResumeAsync(OrderPromotionReserveAuthority authority, CancellationToken token);

    /// <summary>Recovers the same durable operation and never opens a second checkout after a lost response.</summary>
    Task<StorefrontStartPaymentResult> ResumeAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionReserveAuthority authority,
        OrderPromotionReserveReceipt receipt, CancellationToken token);

    /// <summary>Continues the existing exact reserved operation via the canonical Order/Inventory/Payment lifecycle.</summary>
    Task<StorefrontStartPaymentResult> ContinueAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionCheckoutAcceptanceBinding binding,
        OrderPromotionReserveReceipt receipt, CancellationToken token);
}

/// <summary>
/// Order-owned source handoff between a freshly revalidated payable and the S14 durable protocol.
/// No ambient transaction, no self-issued approval, no legacy fallback, and no fabricated reserve.
/// </summary>
public sealed class StorefrontPromotionAcceptanceHandoff(
    ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICartQueryGateway carts, IClock clock, OrderPromotionReserveCoordinator coordinator,
    IEnumerable<IAcceptedPromotionIntentStore> intentStores,
    IEnumerable<IOrderPromotionCheckoutPreparedMaterialReader> materialReaders,
    IEnumerable<IStorefrontPromotionCheckoutContinuation> continuations)
{
    /// <summary>Attempts only the exact owner-approved continuation; absent authority stays closed.</summary>
    public async Task<StorefrontStartPaymentResult?> TryStartAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, StorefrontPromotionQuoteView quote, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || !user.IsAuthenticated
            || user.UserId is not Guid actor || actor == Guid.Empty || request.AuthenticatedUserId != actor
            || commerce.Current is not { } context || stores.Current is not { } store
            || store.MerchandisingStoreId is not Guid storeId || storeId == Guid.Empty
            || request.PromotionAcceptance is not { } intent || quote.Status is not ("Quoted" or "NoEligible")
            || quote.Payable is not { } payable || quote.PayableStatus != "Quoted"
            || quote.CartId != request.CartId || quote.CartVersion != request.ExpectedCartVersion
            || quote.Currency is not { Length: > 0 } currency || quote.CurrencyScale is not int scale
            || quote.ProposalId != intent.ProposalId || string.IsNullOrWhiteSpace(quote.MaterialFingerprint)
            || payable.Fingerprint != intent.PayableFingerprint || clock.UtcNow >= payable.ValidUntil
            || selection.PaymentMethodId != intent.PaymentMethodId
            || !long.TryParse(request.ExpectedSelectionRevision, NumberStyles.None, CultureInfo.InvariantCulture,
                out var revision) || revision <= 0)
            return null;
        // Requires independent owner authority AND an actual lifecycle continuation. Merely setting
        // storefront draft mode to V2 cannot grant economic execution or strand a reserved claim.
        var readers = materialReaders.Take(2).ToArray();
        var paths = continuations.Take(2).ToArray();
        if (paths.Length != 1 || (quote.Status == "Quoted" && readers.Length != 1)) return null;
        var cart = await carts.GetCartAsync(request.CartId, new CartAccess(actor, request.GuestSecret), token);
        if (cart is null || cart.Status != CartStatus.Active || cart.Version != request.ExpectedCartVersion
            || string.IsNullOrWhiteSpace(cart.Market)
            || !(store.AllowedMarkets?.Contains(cart.Market) ?? string.Equals(store.Market, cart.Market, StringComparison.Ordinal)))
            return null;
        var scope = new OrderPromotionIntentScope(context.Edition.DeploymentId, context.Edition.Edition.ToString(),
            context.Tenant?.TenantId.Value, storeId, cart.Market);
        bool Current() => user.IsAuthenticated && user.UserId == actor
            && ReferenceEquals(commerce.Current, context) && ReferenceEquals(stores.Current, store)
            && System.Transactions.Transaction.Current is null;
        if (!Current()) return null;

        // The same cart in the same authority namespace cannot mint another checkout/claim simply
        // by changing the price, browser key or selections. Those are bound in the acceptance
        // reference instead; a different material must conflict with the durable operation.
        var key = StableKey(scope, actor, cart.CartId);
        var choices = Choices(intent, currency, revision);
        var gifts = choices.Gifts;
        var reference = Reference(key, scope, actor, request, currency, scale, choices);
        var binding = new OrderPromotionCheckoutAcceptanceBinding(key, scope, actor, cart.Version,
            request.IdempotencyKey.Trim(), intent.ProposalId, quote.MaterialFingerprint!, payable.Fingerprint,
            reference, currency, scale, payable.ValidUntil, quote.Status == "NoEligible", choices);

        if (!await paths[0].CanContinueAsync(binding, token) || !Current() || clock.UtcNow >= binding.QuoteValidUntil) return null;
        if (binding.IsNoEligible)
        {
            if (gifts.Count != 0) return null;
            // The actual independent negative evaluation already proved no grant. There is
            // no claim to accept or reserve. S16 must continue the exact base-payable checkout.
            var negative = await paths[0].ContinueWithoutPromotionAsync(request, selection, binding, token);
            return Current() && negative.CheckoutId == key.CheckoutId ? negative : null;
        }
        var prepared = await readers[0].ReadPreparedAsync(binding, token);
        if (!Current() || prepared is null || prepared.Key != key || prepared.CartVersion != cart.Version
            || prepared.Material is not { } material || material.Scope != scope
            || material.Currency != currency || material.CurrencyScale != scale
            || material.AcceptanceReference != reference || material.ValidUntil > payable.ValidUntil
            || material.Selections.Payment != choices.Payment
            || material.Selections.ShippingSelectionRevision != revision
            || material.Selections.ProtectedCouponReference != choices.ProtectedCouponReference
            || material.Selections.Gifts.Count != gifts.Count
            || !material.Selections.Gifts.ToHashSet().SetEquals(gifts)) return null;
        // The existing coordinator independently verifies the exact signed owner plan and primary
        // accepted intent, then recovers/reserves that same operation. Hashes alone are not authority.
        var accepted = await coordinator.AcceptAsync(new(key, cart.Version, prepared.IntentSchemaVersion,
            prepared.AcceptedPlanFingerprint, prepared.PolicyVersion, material), token);
        if (!Current() || accepted.Outcome is not (OrderPromotionReserveOutcome.Accepted or OrderPromotionReserveOutcome.Reserved))
            return null;
        var reserved = await coordinator.ReserveAcceptedAsync(key, token);
        if (!Current() || reserved.Outcome != OrderPromotionReserveOutcome.Reserved
            || reserved.Receipt is not { } receipt || receipt.OperationId != key.OperationId
            || receipt.ClaimId != key.ClaimId || receipt.CheckoutId != key.CheckoutId) return null;

        // A proven reserve is not a payment. The independent lifecycle owner must continue the
        // exact operation and recover any late failure; never return a synthesized initiation.
        var result = await paths[0].ContinueAsync(request, selection, binding, receipt, token);
        return Current() && result.CheckoutId == key.CheckoutId ? result : null;
    }

    /// <summary>Reads the exact primary accepted intent before a time-sensitive fresh quote.
    /// Changed idempotency/material is a conflict; an unknown reserve reuses its original operation.
    /// </summary>
    public async Task<StorefrontStartPaymentResult?> TryReplayAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || !user.IsAuthenticated
            || user.UserId is not Guid actor || actor == Guid.Empty || actor != request.AuthenticatedUserId
            || commerce.Current is not { } context || stores.Current is not { } store
            || store.MerchandisingStoreId is not Guid storeId || storeId == Guid.Empty
            || request.PromotionAcceptance is not { } intent
            || !long.TryParse(request.ExpectedSelectionRevision, NumberStyles.None, CultureInfo.InvariantCulture,
                out var revision) || revision <= 0) return null;
        var primary = intentStores.Take(2).ToArray();
        var paths = continuations.Take(2).ToArray();
        if (primary.Length != 1 || paths.Length != 1) return null;
        var scope = new OrderPromotionIntentScope(context.Edition.DeploymentId, context.Edition.Edition.ToString(),
            context.Tenant?.TenantId.Value, storeId, store.Market ?? string.Empty);
        var key = StableKey(scope, actor, request.CartId);
        bool Current() => user.IsAuthenticated && user.UserId == actor
            && ReferenceEquals(commerce.Current, context) && ReferenceEquals(stores.Current, store)
            && System.Transactions.Transaction.Current is null;
        var record = await primary[0].ReadOwnedAsync(key, actor, token);
        if (!Current())
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
        if (record is null)
        {
            // Negative V2 checkouts have no S14 intent. The continuation must prove the
            // existing canonical Order operation and exact acceptance before resuming.
            var negative = await paths[0].TryResumeWithoutPromotionAsync(request, selection, key, token);
            if (!Current())
                return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
            return negative?.CheckoutId == key.CheckoutId ? negative : null;
        }
        if (AcceptedPromotionIntentMaterialCodec.Decode(record) is not { } material
            || material.Scope.DeploymentId != scope.DeploymentId || material.Scope.Edition != scope.Edition
            || material.Scope.TenantId != scope.TenantId || material.Scope.StoreId != scope.StoreId
            || !(store.AllowedMarkets?.Contains(material.Scope.Market)
                ?? string.Equals(store.Market, material.Scope.Market, StringComparison.Ordinal)))
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
        var choices = Choices(intent, material.Currency, revision);
        if (record.CartVersion != request.ExpectedCartVersion || intent.PaymentMethodId != selection.PaymentMethodId
            || material.AcceptanceReference != Reference(key, material.Scope, actor, request,
                material.Currency, material.CurrencyScale, choices))
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionQuoteChanged);
        var authority = new OrderPromotionReserveAuthority(key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId, key.CartId,
            record.CartVersion, record.IntentSchemaVersion, record.CustomerId, record.ActorUserId,
            record.AcceptedPlanFingerprint, record.PolicyVersion, material, clock.UtcNow >= material.ValidUntil);
        if (!await paths[0].CanResumeAsync(authority, token) || !Current())
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
        var reserved = await coordinator.ReserveAcceptedAsync(key, token);
        if (!Current() || reserved.Outcome != OrderPromotionReserveOutcome.Reserved
            || reserved.Receipt is not { } receipt || receipt.OperationId != key.OperationId
            || receipt.ClaimId != key.ClaimId || receipt.CheckoutId != key.CheckoutId)
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
        var result = await paths[0].ResumeAsync(request, selection, authority, receipt, token);
        return Current() && result.CheckoutId == key.CheckoutId ? result
            : StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);
    }

    private static OrderPromotionIntentSelections Choices(StorefrontPromotionAcceptanceInput intent, string currency, long revision) =>
        new(new(currency, intent.PaymentMethodId), revision,
            (intent.GiftSelections ?? []).Select(g => new OrderPromotionGiftChoice(g.CampaignId, g.RevisionId,
                g.TermsFingerprint, g.BenefitId, g.RowId, g.EffectiveCommitmentId, g.CompositionFingerprint))
                .OrderBy(g => g.CampaignId).ThenBy(g => g.RevisionId).ThenBy(g => g.BenefitId)
                .ThenBy(g => g.RowId).ThenBy(g => g.EffectiveCommitmentId).ToArray(), intent.ProtectedCouponReference);

    // The payable fingerprint already binds the full Promotion material and validity window.
    // Binding it here lets recovery recompute this reference from the original exact request
    // and immutable S14 material, even after the previous quote expires or the cart is converted.
    private static string Reference(OrderPromotionReserveLookup key, OrderPromotionIntentScope scope, Guid actor,
        StorefrontStartPaymentRequest request, string currency, int scale, OrderPromotionIntentSelections choices) =>
        "s15:" + Digest(new
        {
            Purpose = "tooba.order.promotion-checkout-acceptance.v2", Key = key, Scope = scope,
            Actor = actor, CartVersion = request.ExpectedCartVersion, IdempotencyKey = request.IdempotencyKey.Trim(),
            ProposalId = request.PromotionAcceptance!.ProposalId, Payable = request.PromotionAcceptance.PayableFingerprint,
            Currency = currency, Scale = scale, Selections = choices,
        });

    internal static OrderPromotionReserveLookup StableKey(OrderPromotionIntentScope scope, Guid actor, Guid cartId)
    {
        Guid Id(string purpose)
        {
            var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            { Purpose = "tooba.order.promotion-checkout.v2." + purpose, Scope = new { scope.DeploymentId, scope.Edition, scope.TenantId, scope.StoreId }, Actor = actor, CartId = cartId }));
            // RFC-compatible version-8 deterministic identity, independent per purpose.
            var bytes = hash[..16];
            bytes[7] = (byte)((bytes[7] & 0x0f) | 0x80);
            bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
            return new Guid(bytes);
        }
        return new(Id("operation"), Id("intent"), Id("claim"), Id("checkout"), cartId);
    }

    private static string Digest<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value))).ToLowerInvariant();
}
