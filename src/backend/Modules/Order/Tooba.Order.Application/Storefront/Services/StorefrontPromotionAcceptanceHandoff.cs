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
    IEnumerable<IStorefrontPromotionCheckoutContinuation> continuations,
    IEnumerable<IOrderPromotionOriginalCapturePort>? originalCaptures = null)
{
    /// <summary>Attempts only the exact owner-approved continuation; absent authority stays closed.</summary>
    public async Task<StorefrontStartPaymentResult?> TryStartAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, StorefrontPromotionQuoteView quote, CancellationToken token,
        StorefrontPromotionAcceptanceQuoteCapture? capture = null)
    {
        token.ThrowIfCancellationRequested();
        if (request.PromotionRecoveryOnly || capture is null || string.IsNullOrWhiteSpace(request.IdempotencyKey)
            || !string.IsNullOrWhiteSpace(request.CouponCode) || System.Transactions.Transaction.Current is not null || !user.IsAuthenticated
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
        var originals = (originalCaptures ?? []).Take(2).ToArray();
        if (paths.Length != 1 || originals.Length != 1 || (quote.Status == "Quoted" && readers.Length != 1)) return null;
        var cart = await carts.GetCartAsync(request.CartId, new CartAccess(actor, request.GuestSecret), token);
        if (cart is null || cart.Status != CartStatus.Active || cart.AccessKind != CartAccessKind.Authenticated
            || cart.OwnerUserId != actor || cart.Version != request.ExpectedCartVersion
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

        // Readiness and the actual owner locator are read-only. No H0 write without an actual
        // continuation; no reserve, checkout or payment before independently read-back H0.
        if (!await paths[0].CanContinueAsync(binding, token) || !Current() || clock.UtcNow >= binding.QuoteValidUntil)
            return null;
        var prepared = binding.IsNoEligible ? null : await ReadPreparedAsync(readers[0], binding, token);
        if (!Current() || capture.ShippingGroups is null || !binding.IsNoEligible && prepared is null
            || binding.IsNoEligible && gifts.Count != 0) return null;
        var deadline = OriginalDeadline(binding, capture);
        if (clock.UtcNow >= deadline || prepared is not null && prepared.Material.ValidUntil > deadline) return null;
        var written = await originals[0].CaptureOriginalAsync(binding, capture, token);
        if (!Current()) return Unavailable();
        if (written.Status == OrderPromotionOriginalCaptureStatus.Conflict)
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionQuoteChanged);
        if (written.Status != OrderPromotionOriginalCaptureStatus.Found || written.Original is not { } original
            || !ExactBinding(original.Binding, binding) || !ValidReceipt(original)) return Unavailable();

        return await ContinueCapturedAsync(request, selection, original, prepared, paths[0], Current, token);
    }

    /// <summary>Reads the exact primary H0 and S14 intent before any time-sensitive fresh quote.
    /// Only proven primary absence returns null. Unknown or changed material is never permission to reprice.</summary>
    public async Task<StorefrontStartPaymentResult?> TryReplayAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || !user.IsAuthenticated
            || user.UserId is not Guid actor || actor == Guid.Empty || actor != request.AuthenticatedUserId
            || commerce.Current is not { } context || stores.Current is not { } store
            || store.MerchandisingStoreId is not Guid storeId || storeId == Guid.Empty
            || request.PromotionAcceptance is null
            || !long.TryParse(request.ExpectedSelectionRevision, NumberStyles.None, CultureInfo.InvariantCulture,
                out var revision) || revision <= 0) return Unavailable();
        var primary = intentStores.Take(2).ToArray();
        var paths = continuations.Take(2).ToArray();
        var originals = (originalCaptures ?? []).Take(2).ToArray();
        if (primary.Length != 1 || paths.Length != 1 || originals.Length != 1) return Unavailable();
        var scope = new OrderPromotionIntentScope(context.Edition.DeploymentId, context.Edition.Edition.ToString(),
            context.Tenant?.TenantId.Value, storeId, store.Market ?? string.Empty);
        var key = StableKey(scope, actor, request.CartId);
        bool Current() => user.IsAuthenticated && user.UserId == actor
            && ReferenceEquals(commerce.Current, context) && ReferenceEquals(stores.Current, store)
            && System.Transactions.Transaction.Current is null;
        var lookup = await originals[0].ReadOriginalAsync(key, actor, token);
        if (!Current()) return Unavailable();
        if (lookup.Status == OrderPromotionOriginalCaptureStatus.Absent && lookup.Original is null)
            return request.PromotionRecoveryOnly ? Unavailable() : null;
        if (lookup.Status != OrderPromotionOriginalCaptureStatus.Found || lookup.Original is not { } original
            || !ValidReceipt(original)) return Unavailable();
        var binding = original.Binding;
        if (binding.Key != key || binding.ActorUserId != actor
            || binding.Scope.DeploymentId != scope.DeploymentId || binding.Scope.Edition != scope.Edition
            || binding.Scope.TenantId != scope.TenantId || binding.Scope.StoreId != scope.StoreId
            || !(store.AllowedMarkets?.Contains(binding.Scope.Market)
                ?? string.Equals(store.Market, binding.Scope.Market, StringComparison.Ordinal)))
            return Unavailable();
        if (!MatchesOriginalRequest(binding, request, selection.PaymentMethodId, revision))
            return StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionQuoteChanged);

        var record = await primary[0].ReadOwnedAsync(key, actor, token);
        if (!Current()) return Unavailable();
        if (binding.IsNoEligible)
        {
            if (record is not null) return Unavailable(); // negative cannot coexist with a positive S14 intent
            var negative = await paths[0].TryResumeWithoutPromotionAsync(request, selection, key, token);
            if (!Current()) return Unavailable();
            if (negative is not null) return negative.CheckoutId == key.CheckoutId ? negative : Unavailable();
            // Only an exact non-recovery-only resubmission within the original validity may
            // continue that SAME durable negative operation; never a new quote or checkout ID.
            if (request.PromotionRecoveryOnly || clock.UtcNow >= OriginalDeadline(original)
                || !await paths[0].CanContinueAsync(binding, token) || !Current()) return Unavailable();
            return await ContinueCapturedAsync(request, selection, original, null, paths[0], Current, token);
        }
        if (record is null)
        {
            // The original H0 may have committed before S14 acceptance. Null S14 is not proof of
            // no reserve. Strict recovery-only must not create an intent. A live explicit repeat
            // may call the existing idempotent signed Accept on the same binding, never reprice.
            if (request.PromotionRecoveryOnly || clock.UtcNow >= binding.QuoteValidUntil
                || !await paths[0].CanContinueAsync(binding, token) || !Current()) return Unavailable();
            var readers = materialReaders.Take(2).ToArray();
            if (readers.Length != 1) return Unavailable();
            var prepared = await ReadPreparedAsync(readers[0], binding, token);
            if (!Current() || prepared is null) return Unavailable();
            return await ContinueCapturedAsync(request, selection, original, prepared, paths[0], Current, token);
        }
        if (record.CartVersion != binding.CartVersion || record.ActorUserId != actor
            || AcceptedPromotionIntentMaterialCodec.Decode(record) is not { } material
            || !ExactMaterial(material, binding) || material.ValidUntil > OriginalDeadline(original)) return Unavailable();
        var authority = new OrderPromotionReserveAuthority(key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId, key.CartId,
            record.CartVersion, record.IntentSchemaVersion, record.CustomerId, record.ActorUserId,
            record.AcceptedPlanFingerprint, record.PolicyVersion, material, clock.UtcNow >= material.ValidUntil);
        // Strict recovery must not transition Accepted -> ReservePending or dispatch an unresolved
        // ReservePending operation. A later explicit same-original resubmission is a separate command.
        if (request.PromotionRecoveryOnly && (record.Status is "Accepted" or "ReservePending")) return Unavailable();
        if (!await paths[0].CanResumeAsync(authority, token) || !Current()) return Unavailable();
        var reserved = await coordinator.ReserveAcceptedAsync(key, token);
        if (!Current() || reserved.Outcome != OrderPromotionReserveOutcome.Reserved
            || reserved.Receipt is not { } receipt || receipt.OperationId != key.OperationId
            || receipt.ClaimId != key.ClaimId || receipt.CheckoutId != key.CheckoutId)
            return Unavailable();
        var result = await paths[0].ResumeAsync(request, selection, authority, receipt, token);
        return Current() && result.CheckoutId == key.CheckoutId ? result : Unavailable();
    }

    private async Task<StorefrontStartPaymentResult> ContinueCapturedAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionOriginalCaptureReceipt original,
        OrderPromotionCheckoutPreparedMaterial? prepared, IStorefrontPromotionCheckoutContinuation path,
        Func<bool> current, CancellationToken token)
    {
        var binding = original.Binding;
        var key = binding.Key;
        var deadline = OriginalDeadline(original);
        // This method is only reachable from a verified original H0 receipt. Readiness cannot
        // create it. Expired fresh acceptance cannot create a new S14 intent or negative checkout.
        if (!current() || request.PromotionRecoveryOnly || clock.UtcNow >= deadline)
            return Unavailable();
        if (binding.IsNoEligible)
        {
            if (binding.Selections.Gifts.Count != 0 || prepared is not null) return Unavailable();
            var negative = await path.ContinueWithoutPromotionAsync(request, selection, binding, token);
            return current() && negative.CheckoutId == key.CheckoutId ? negative : Unavailable();
        }
        if (prepared is null || prepared.Key != key || prepared.CartVersion != binding.CartVersion
            || !ExactMaterial(prepared.Material, binding) || prepared.Material.ValidUntil > deadline) return Unavailable();
        var accepted = await coordinator.AcceptAsync(new(key, binding.CartVersion, prepared.IntentSchemaVersion,
            prepared.AcceptedPlanFingerprint, prepared.PolicyVersion, prepared.Material), token);
        if (!current() || accepted.Outcome is not (OrderPromotionReserveOutcome.Accepted or OrderPromotionReserveOutcome.Reserved))
            return Unavailable();
        var reserved = await coordinator.ReserveAcceptedAsync(key, token);
        if (!current() || reserved.Outcome != OrderPromotionReserveOutcome.Reserved
            || reserved.Receipt is not { } receipt || receipt.OperationId != key.OperationId
            || receipt.ClaimId != key.ClaimId || receipt.CheckoutId != key.CheckoutId) return Unavailable();
        var result = await path.ContinueAsync(request, selection, binding, receipt, token);
        return current() && result.CheckoutId == key.CheckoutId ? result : Unavailable();
    }

    private static async Task<OrderPromotionCheckoutPreparedMaterial?> ReadPreparedAsync(
        IOrderPromotionCheckoutPreparedMaterialReader reader, OrderPromotionCheckoutAcceptanceBinding binding,
        CancellationToken token)
    {
        var prepared = await reader.ReadPreparedAsync(binding, token);
        return prepared is not null && prepared.Key == binding.Key && prepared.CartVersion == binding.CartVersion
            && ExactMaterial(prepared.Material, binding) ? prepared : null;
    }

    private static bool ExactMaterial(OrderPromotionAcceptedMaterial? material, OrderPromotionCheckoutAcceptanceBinding binding) =>
        material is not null && material.Scope == binding.Scope && material.Currency == binding.Currency
        && material.CurrencyScale == binding.CurrencyScale && material.AcceptanceReference == binding.AcceptanceReference
        && material.ValidUntil <= binding.QuoteValidUntil && ExactSelections(material.Selections, binding.Selections);

    private static bool ExactSelections(OrderPromotionIntentSelections? left, OrderPromotionIntentSelections? right) =>
        left is not null && right is not null && left.Payment == right.Payment
        && left.ShippingSelectionRevision == right.ShippingSelectionRevision
        && left.ProtectedCouponReference == right.ProtectedCouponReference
        && left.Gifts is not null && right.Gifts is not null && left.Gifts.Count == right.Gifts.Count
        && left.Gifts.ToHashSet().Count == left.Gifts.Count && right.Gifts.ToHashSet().Count == right.Gifts.Count
        && left.Gifts.ToHashSet().SetEquals(right.Gifts);

    private static bool ExactBinding(OrderPromotionCheckoutAcceptanceBinding left, OrderPromotionCheckoutAcceptanceBinding right) =>
        left is not null && right is not null && left.Key == right.Key && left.Scope == right.Scope
        && left.ActorUserId == right.ActorUserId && left.CartVersion == right.CartVersion
        && left.IdempotencyKey == right.IdempotencyKey && left.ProposalId == right.ProposalId
        && left.ProposalMaterialFingerprint == right.ProposalMaterialFingerprint
        && left.PayableFingerprint == right.PayableFingerprint && left.AcceptanceReference == right.AcceptanceReference
        && left.Currency == right.Currency && left.CurrencyScale == right.CurrencyScale
        && left.QuoteValidUntil == right.QuoteValidUntil && left.IsNoEligible == right.IsNoEligible
        && ExactSelections(left.Selections, right.Selections);

    private static DateTimeOffset OriginalDeadline(OrderPromotionOriginalCaptureReceipt original) =>
        OriginalDeadline(original.Binding, original.Capture);

    private static DateTimeOffset OriginalDeadline(OrderPromotionCheckoutAcceptanceBinding binding,
        StorefrontPromotionAcceptanceQuoteCapture capture)
    {
        var deadline = binding.QuoteValidUntil;
        if (capture.CartExpiresAt is { } cartDeadline && cartDeadline < deadline) deadline = cartDeadline;
        foreach (var group in capture.ShippingGroups)
            if (group.Plan.AcceptedEvidence?.CarrierQuote is { } carrier && carrier.FreshUntilUtc < deadline)
                deadline = carrier.FreshUntilUtc;
        return deadline;
    }

    private static bool ValidReceipt(OrderPromotionOriginalCaptureReceipt receipt) =>
        receipt.Binding is { Key: not null, Scope: not null, Selections: not null } binding
        && receipt.Capture is { Identity: not null, Payable: not null, ShippingGroups: not null } capture
        && receipt.Fingerprint is { Length: 64 } && receipt.Fingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
        && receipt.CapturedAt.Offset == TimeSpan.Zero && receipt.CapturedAt >= capture.Identity.ValidFrom
        && receipt.CapturedAt < binding.QuoteValidUntil && binding.Key.CartId == capture.Identity.CartId
        && binding.ActorUserId == capture.ActorUserId && binding.Scope.Market == capture.Market
        && binding.CartVersion == capture.Identity.CartVersion && binding.PayableFingerprint == capture.Payable.Fingerprint
        && binding.QuoteValidUntil == capture.Payable.ValidUntil && binding.IsNoEligible == capture.IsNoEligible;

    internal static bool MatchesOriginalRequest(OrderPromotionCheckoutAcceptanceBinding binding,
        StorefrontStartPaymentRequest request, Guid? selectedMethodId, long revision)
    {
        if (request.PromotionAcceptance is not { } intent || request.AuthenticatedUserId != binding.ActorUserId
            || request.CartId != binding.Key.CartId || request.ExpectedCartVersion != binding.CartVersion
            || string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Trim() != binding.IdempotencyKey
            || !string.IsNullOrWhiteSpace(request.CouponCode)
            || intent.ProposalId != binding.ProposalId || intent.PayableFingerprint != binding.PayableFingerprint
            || selectedMethodId != intent.PaymentMethodId || intent.PaymentMethodId == Guid.Empty
            || revision <= 0) return false;
        var choices = Choices(intent, binding.Currency, revision);
        return ExactSelections(binding.Selections, choices)
            && binding.AcceptanceReference == Reference(binding.Key, binding.Scope, binding.ActorUserId, request,
                binding.Currency, binding.CurrencyScale, choices);
    }

    private static StorefrontStartPaymentResult Unavailable() =>
        StorefrontStartPaymentComposer.Reject(StorefrontStartPaymentFault.PromotionAcceptanceUnavailable);

    private static OrderPromotionIntentSelections Choices(StorefrontPromotionAcceptanceInput intent, string currency, long revision) =>
        new(new(currency, intent.PaymentMethodId), revision,
            (intent.GiftSelections ?? []).Select(g => new OrderPromotionGiftChoice(g.CampaignId, g.RevisionId,
                g.TermsFingerprint, g.BenefitId, g.RowId, g.EffectiveCommitmentId, g.CompositionFingerprint))
                .OrderBy(g => g.CampaignId).ThenBy(g => g.RevisionId).ThenBy(g => g.BenefitId)
                .ThenBy(g => g.RowId).ThenBy(g => g.EffectiveCommitmentId).ToArray(), intent.ProtectedCouponReference);

    // The payable fingerprint already binds the full Promotion material and validity window.
    // Binding it here lets recovery recompute this reference from the original exact request
    // and immutable S14 material, even after the previous quote expires or the cart is converted.
    internal static string Reference(OrderPromotionReserveLookup key, OrderPromotionIntentScope scope, Guid actor,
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
