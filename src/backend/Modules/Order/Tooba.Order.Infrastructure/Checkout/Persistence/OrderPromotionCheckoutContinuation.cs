using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Payment.Contracts.FinancialLifecycle;
using Tooba.Payment.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Actual owner admission fact, independently read before H0 or any reserve.
/// The independent owner must approve the exact H0-H4 schema/path, D01 method/finality,
/// D02 tax treatment, D07 deployment/authority and known/unknown compensation boundary.
/// Merely registering this candidate, matching a fingerprint or enabling V2 is not approval.</summary>
internal sealed record OrderPromotionCheckoutAdmission(OrderPromotionCheckoutAcceptanceBinding Binding,
    string ArchitectureFreezeReference, string PaymentPolicyReference, string TaxPolicyReference,
    string OwnerAuthorityReference, DateTimeOffset ValidUntil);

internal interface IOrderPromotionCheckoutAdmissionReader
{
    Task<OrderPromotionCheckoutAdmission?> ReadApprovedAsync(OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token);
}

/// <summary>Canonical staged S16 continuation candidate. Actual H0 -> actual S14/H1 -> owner Tax ->
/// original stock preparation + reserve -> actual physical and shipping facts -> local Order/Cart/H2
/// co-commit -> separately approved Payment V2. Strict recovery-only performs none of those mutations.
/// Remains unregistered until independent gate and placement authority implementations/approvals exist.</summary>
internal sealed class OrderPromotionCheckoutContinuation(OrderPromotionCheckoutCaptureStore captures,
    IOrderPromotionReserveIntentReader intents, IPromotionClaimAllocationsV2 claimAllocations,
    IOrderPromotionCheckoutAdmissionReader admission,
    OrderPromotionCheckoutTaxEvidenceProducer taxes, OrderPromotionStockReservationCoordinator inventory,
    OrderPromotionCheckoutOwnerFactsProducer ownerFacts, OrderPromotionCheckoutFinalizationStore finalizer,
    IPaymentV2InitiationPort payments, ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext stores, IClock clock, int maximumCaptureBytes, int maximumCartLines,
    int maximumPreparationBytes, int maximumHistoryBytes, int rowBudget, int maximumPoolRows)
    : IStorefrontPromotionCheckoutContinuation
{
    private bool Current(OrderPromotionCheckoutAcceptanceBinding binding) =>
        user.IsAuthenticated && user.UserId == binding.ActorUserId
        && System.Transactions.Transaction.Current is null
        && OrderPromotionIntentScopeAuthority.Matches(binding.Scope, commerce.Current, stores.Current);

    public async Task<bool> CanContinueAsync(OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token)
    {
        if (binding is null || !Current(binding) || clock.UtcNow >= binding.QuoteValidUntil
            || maximumCaptureBytes <= 0 || maximumCartLines <= 0 || maximumPreparationBytes <= 0
            || maximumHistoryBytes <= 0 || rowBudget is <= 0 or int.MaxValue || maximumPoolRows <= 0) return false;
        var fact = await admission.ReadApprovedAsync(binding, token);
        return Current(binding) && fact is not null && ExactBinding(fact.Binding, binding) && fact.ValidUntil > clock.UtcNow
            && fact.ValidUntil <= binding.QuoteValidUntil && Text(fact.ArchitectureFreezeReference)
            && Text(fact.PaymentPolicyReference) && Text(fact.TaxPolicyReference) && Text(fact.OwnerAuthorityReference);
    }

    public async Task<bool> CanResumeAsync(OrderPromotionReserveAuthority authority, CancellationToken token)
    {
        if (authority is null) return false;
        var key = new OrderPromotionReserveLookup(authority.OperationId, authority.IntentId, authority.ClaimId,
            authority.CheckoutId, authority.CartId);
        var original = await captures.ReadOwnedAsync(key, authority.ActorUserId, maximumCaptureBytes, token);
        if (original is null || original.Envelope.Binding.IsNoEligible || !Current(original.Envelope.Binding)) return false;
        var b = original.Envelope.Binding;
        var committed = await finalizer.ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes, rowBudget, token);
        return committed is not null || await CanContinueAsync(b, token);
    }

    public async Task<StorefrontStartPaymentResult> ContinueWithoutPromotionAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token)
    {
        if (binding is null || !binding.IsNoEligible || request.PromotionRecoveryOnly || !RequestMatches(request, selection, binding))
            return Reject();
        var original = await captures.ReadOwnedAsync(binding.Key, binding.ActorUserId, maximumCaptureBytes, token);
        return original is null || !ExactBinding(original.Envelope.Binding, binding) ? Reject()
            : await ContinueOriginalAsync(request, selection, original, null, null, token);
    }

    public async Task<StorefrontStartPaymentResult?> TryResumeWithoutPromotionAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionReserveLookup key, CancellationToken token)
    {
        if (user.UserId is not Guid actor || actor == Guid.Empty) return Reject();
        var original = await captures.ReadOwnedAsync(key, actor, maximumCaptureBytes, token);
        if (original is null || !original.Envelope.Binding.IsNoEligible || !RequestMatches(request, selection, original.Envelope.Binding))
            return Reject();
        var existing = await finalizer.ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes, rowBudget, token);
        // Null only says no independently verified committed receipt. Outer acceptance owner alone
        // may decide explicit same-original continuation; strict recovery remains read-only.
        return existing is null ? null : await FinishPaymentAsync(request, selection, original, existing, true, token);
    }

    public async Task<StorefrontStartPaymentResult> ContinueAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionCheckoutAcceptanceBinding binding,
        OrderPromotionReserveReceipt receipt, CancellationToken token)
    {
        if (binding is null || binding.IsNoEligible || request.PromotionRecoveryOnly || !RequestMatches(request, selection, binding))
            return Reject();
        var original = await captures.ReadOwnedAsync(binding.Key, binding.ActorUserId, maximumCaptureBytes, token);
        var authority = await intents.ReadAsync(binding.Key, token);
        return original is null || !ExactBinding(original.Envelope.Binding, binding) || authority is null ? Reject()
            : await ContinueOriginalAsync(request, selection, original, authority, receipt, token);
    }

    public async Task<StorefrontStartPaymentResult> ResumeAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OrderPromotionReserveAuthority authority,
        OrderPromotionReserveReceipt receipt, CancellationToken token)
    {
        if (authority is null) return Reject();
        var key = new OrderPromotionReserveLookup(authority.OperationId, authority.IntentId, authority.ClaimId,
            authority.CheckoutId, authority.CartId);
        var original = await captures.ReadOwnedAsync(key, authority.ActorUserId, maximumCaptureBytes, token);
        if (original is null || original.Envelope.Binding.IsNoEligible || !RequestMatches(request, selection, original.Envelope.Binding))
            return Reject();
        return await ContinueOriginalAsync(request, selection, original, authority, receipt, token);
    }

    private async Task<StorefrontStartPaymentResult> ContinueOriginalAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, CancellationToken token)
    {
        var b = original.Envelope.Binding;
        if (!RequestMatches(request, selection, b)) return Reject();
        var existing = await finalizer.ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes, rowBudget, token);
        if (existing is not null) return await FinishPaymentAsync(request, selection, original, existing, true, token);
        if (request.PromotionRecoveryOnly || !await CanContinueAsync(b, token)) return Reject();

        PromotionClaimAllocationsSnapshot? h1 = null;
        if (!b.IsNoEligible)
        {
            if (authority is null || reserve is null || authority.ActorUserId != b.ActorUserId
                || authority.OperationId != b.Key.OperationId || authority.CheckoutId != b.Key.CheckoutId
                || authority.IntentId != b.Key.IntentId || authority.ClaimId != b.Key.ClaimId
                || authority.CartId != b.Key.CartId || authority.Material.ValidUntil <= clock.UtcNow) return Reject();
            var allocation = await claimAllocations.ReadAsync(new(b.Key.ClaimId, b.Key.CheckoutId, b.Key.CartId,
                b.CartVersion, b.Key.IntentId, b.Key.OperationId, authority.AcceptedPlanFingerprint, authority.PolicyVersion), token);
            if (allocation.IsFailure || allocation.Value is not { } actual) return Reject();
            h1 = actual;
        }
        // Check exact classified D02 evidence before acquiring any Inventory effect.
        var tax = await taxes.CalculateAsync(original, authority, reserve, h1, clock.UtcNow, rowBudget, token);
        if (tax is null || !await CanContinueAsync(b, token)) return Reject();
        var stock = await inventory.ReserveForCreationAsync(original, authority, reserve, h1, maximumCartLines,
            maximumPreparationBytes, rowBudget, maximumPoolRows, token);
        if (stock is null || stock.Stock.Outcome != PromotionCheckoutStockOutcome.Live || !Current(b)) return Reject();
        var owners = await ownerFacts.ReadAsync(original, authority, reserve, h1, stock, tax, clock.UtcNow, rowBudget, token);
        if (owners is null || !await CanContinueAsync(b, token)) return Reject();
        var committed = await finalizer.CommitNewAsync(original, authority, reserve, h1, owners, tax,
            maximumCartLines, maximumPreparationBytes, maximumHistoryBytes, rowBudget, token);
        if (committed is null) return Reject(); // no inferred absence, release or alternate checkout
        return await FinishPaymentAsync(request, selection, original, committed, false, token);
    }

    private async Task<StorefrontStartPaymentResult> FinishPaymentAsync(StorefrontStartPaymentRequest request,
        StorefrontProviderSelection selection, OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionCheckoutCommittedReceipt committed, bool replayed, CancellationToken token)
    {
        var b = original.Envelope.Binding;
        var h = committed.History;
        if (!RequestMatches(request, selection, b) || committed.CheckoutId != b.Key.CheckoutId
            || h.PaymentMethodId != selection.PaymentMethodId || committed.OperationId != b.Key.OperationId) return Reject();
        var lookup = new PaymentV2InitiationLookup(h.CheckoutId, b.Key.OperationId, b.Key.IntentId, b.Key.ClaimId,
            b.Key.CartId, h.PaymentMethodId, h.SnapshotFingerprint);
        // Recovery-only is strictly read-only, including Payment. No substitute payment method
        // or synthetic success for no payable, unknown dispatch, or missing original owner outcome.
        var payment = request.PromotionRecoveryOnly ? await payments.ReadAsync(lookup, token)
            : await payments.StartAsync(lookup, token);
        var key = $"promotion-v2:{b.Key.OperationId:N}";
        if (payment is null || payment.Lookup != lookup || payment.State != PaymentV2InitiationState.ProviderRecorded
            || string.IsNullOrWhiteSpace(payment.RedirectUrl) || payment.RedirectExpiresAt <= clock.UtcNow)
            return new(StorefrontStartPaymentOutcome.HoldPreparationFailed, StorefrontStartPaymentFault.None, h.CheckoutId,
                replayed, key, key, "payment.v2.original_recovery_required", null, 0, null, null, [], null, null,
                null, null, null, 0, h.Currency, false);
        return new(StorefrontStartPaymentOutcome.Initiated, StorefrontStartPaymentFault.None, h.CheckoutId, replayed,
            key, key, null, null, 0, null, null, [], payment.PaymentId, payment.AttemptId, "Pending", payment.ProviderCode,
            payment.RedirectUrl, OrderAcceptedV2Amounts.Money(original.Envelope.Capture.AcceptedPayableMinor, h.CurrencyScale),
            h.Currency, payment.ProviderCode == "webhook");
    }

    private bool RequestMatches(StorefrontStartPaymentRequest r, StorefrontProviderSelection s,
        OrderPromotionCheckoutAcceptanceBinding b) =>
        Current(b) && r.AuthenticatedUserId == b.ActorUserId && r.CartId == b.Key.CartId
        && r.ExpectedCartVersion == b.CartVersion && r.IdempotencyKey?.Trim() == b.IdempotencyKey
        && !r.UseWallet && r.PromotionAcceptance?.PayableFingerprint == b.PayableFingerprint
        && s.PaymentMethodId == b.Selections.Payment?.MethodId;

    private static bool ExactBinding(OrderPromotionCheckoutAcceptanceBinding a, OrderPromotionCheckoutAcceptanceBinding b) =>
        a is not null && b is not null && a.Selections is not null && b.Selections is not null
        && (a with { Selections = b.Selections }) == b
        && a.Selections.Payment == b.Selections.Payment
        && a.Selections.ShippingSelectionRevision == b.Selections.ShippingSelectionRevision
        && a.Selections.ProtectedCouponReference == b.Selections.ProtectedCouponReference
        && a.Selections.Gifts.Count == b.Selections.Gifts.Count
        && a.Selections.Gifts.ToHashSet().Count == a.Selections.Gifts.Count
        && a.Selections.Gifts.ToHashSet().SetEquals(b.Selections.Gifts);

    private static bool Text(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static StorefrontStartPaymentResult Reject() =>
        new(StorefrontStartPaymentOutcome.InvalidRequest, StorefrontStartPaymentFault.PromotionAcceptanceUnavailable,
            null, false, string.Empty, string.Empty, null, null, 0, null, null, [], null, null, null, null, null, 0, string.Empty, false);
}

