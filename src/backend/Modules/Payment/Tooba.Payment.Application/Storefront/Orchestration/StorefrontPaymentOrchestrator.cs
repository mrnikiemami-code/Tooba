using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Application.Storefront.Models;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Contracts.Checkout;
using Tooba.Payment.Contracts.Ports;
using Tooba.Payment.Domain.ValueObjects;
using Tooba.Wallet.Contracts.Payments;
using Tooba.Order.Contracts.Payments;
using Tooba.Media.Contracts.Assets;

namespace Tooba.Payment.Application.Storefront.Orchestration;

/// <summary>Application-owned storefront payment orchestration (former Host StorefrontPaymentComposer).</summary>
public sealed class StorefrontPaymentOrchestrator
{
    private readonly ICheckoutPaymentAccessReader _checkouts;
    private readonly ICheckoutActorPolicyPort _actorPolicy;
    private readonly IPaymentDirectory _payments;
    private readonly IOrderPaymentProjection _orderPayments;
    private readonly IWalletOrderPaymentPort _wallets;
    private readonly ICartPaymentQuoteReader _cartQuotes;
    private readonly IPaymentGatewayCatalogPort _catalog;
    private readonly IPaymentMethodStore _methods;
    private readonly IMediaAssetUploadPort _media;
    private readonly IOrderUnpaidRetrySupplyPort _supply;
    private readonly IPaymentExpiryDirectory _expiry;
    private readonly IClock _clock;
    private readonly ILogger<StorefrontPaymentOrchestrator> _logger;

    public StorefrontPaymentOrchestrator(
        ICheckoutPaymentAccessReader checkouts,
        ICheckoutActorPolicyPort actorPolicy,
        IPaymentDirectory payments,
        IOrderPaymentProjection orderPayments,
        IWalletOrderPaymentPort wallets,
        ICartPaymentQuoteReader cartQuotes,
        IPaymentGatewayCatalogPort catalog,
        IPaymentMethodStore methods,
        IMediaAssetUploadPort media,
        IOrderUnpaidRetrySupplyPort supply,
        IPaymentExpiryDirectory expiry,
        IClock clock,
        ILogger<StorefrontPaymentOrchestrator> logger)
    {
        _checkouts = checkouts;
        _actorPolicy = actorPolicy;
        _payments = payments;
        _orderPayments = orderPayments;
        _wallets = wallets;
        _cartQuotes = cartQuotes;
        _catalog = catalog;
        _methods = methods;
        _media = media;
        _supply = supply;
        _expiry = expiry;
        _clock = clock;
        _logger = logger;
    }

    public static Guid ResolvePaymentActor(Guid? authenticatedUserId) =>
        authenticatedUserId is { } userId && userId != Guid.Empty
            ? userId
            : PaymentStorefrontActors.GuestActorId;

    public async Task<StorefrontWalletQuoteDto> GetWalletQuoteAsync(
        Guid checkoutId,
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        await _actorPolicy.EnsureCheckoutActorAsync(cancellationToken);
        var checkout = await _checkouts.GetForMutationAsync(checkoutId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);

        var active = await _methods.ListAsync(activeOnly: true, cancellationToken);
        var walletAvailable = PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Wallet, _catalog);
        var actor = ResolvePaymentActor(authenticatedUserId);
        var quote = await _wallets.QuoteForPayableAsync(
            actor,
            checkout.PayableAmount,
            checkout.Currency,
            cancellationToken);
        return new StorefrontWalletQuoteDto(
            checkout.CheckoutId,
            quote.WalletBalance,
            quote.MaxUsable,
            quote.RemainingPayable,
            walletAvailable && quote.CanPayFullyWithWallet,
            quote.Currency,
            MixedTenderDeferred: true,
            ManualCardToCardEnabled: PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Manual, _catalog),
            WalletEligible: walletAvailable);
    }

    /// <summary>
    /// نقل‌قول کیف‌پول آدرس‌دهی‌شده با سبد برای سطح پیش‌از‌سفارش <c>/payment?cartId=...</c>.
    ///
    /// فقط-خواندن: مبلغ قابل‌پرداخت از ارزیابی authoritative مالکِ Order می‌آید و اعداد کیف‌پول از قرارداد
    /// متعارف <see cref="IWalletOrderPaymentPort"/>؛ هیچ سفارش/رزرو/تبدیل سبدی ساخته نمی‌شود و هیچ
    /// برداشتی از کیف‌پول انجام نمی‌شود. کیف‌پول فقط وقتی به مشتری نشان داده می‌شود که خرچ‌کنندهٔ احراز‌شده
    /// مالک سبد باشد و سرور پوشش کامل مبلغ را اثبات کند؛ مهمان و سبد اثبات‌نشده بدون افشای موجودی
    /// fail-closed می‌شوند.
    /// </summary>
    public async Task<StorefrontWalletQuoteDto> GetCartWalletQuoteAsync(
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        await _actorPolicy.EnsureCheckoutActorAsync(cancellationToken);
        var active = await _methods.ListAsync(activeOnly: true, cancellationToken);
        var walletAvailable = PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Wallet, _catalog);

        var buyer = authenticatedUserId is { } id && id != Guid.Empty ? id : (Guid?)null;
        var cart = await _cartQuotes.GetForCartAsync(cartId, guestSecret, cancellationToken);
        var snapshot = cart.Snapshot;

        if (!cart.IsReady || snapshot is null)
        {
            // سبد ناشناس/بیگانه/غیرفعال یا بدون انتخاب ارسال: هیچ عددی ادعا نمی‌شود.
            return new StorefrontWalletQuoteDto(
                CheckoutId: null,
                WalletBalance: 0m,
                MaxUsable: 0m,
                RemainingPayable: 0m,
                CanPayFullyWithWallet: false,
                Currency: string.Empty,
                MixedTenderDeferred: true,
                ManualCardToCardEnabled: PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Manual, _catalog),
                CartId: null,
                CartVersion: 0,
                PayableAmount: 0m,
                CartQuoteStatus: cart.Status.ToString(),
                WalletEligible: false);
        }

        if (buyer is null)
        {
            // مهمان کیف‌پول ندارد؛ مبلغ سبد گزارش می‌شود اما کیف‌پول و موجودی افشا نمی‌شود.
            return new StorefrontWalletQuoteDto(
                CheckoutId: null,
                WalletBalance: 0m,
                MaxUsable: 0m,
                RemainingPayable: snapshot.PayableAmount,
                CanPayFullyWithWallet: false,
                Currency: snapshot.Currency,
                MixedTenderDeferred: true,
                ManualCardToCardEnabled: PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Manual, _catalog),
                CartId: snapshot.CartId,
                CartVersion: snapshot.CartVersion,
                PayableAmount: snapshot.PayableAmount,
                CartQuoteStatus: cart.Status.ToString(),
                WalletEligible: false);
        }

        var quote = await _wallets.QuoteForPayableAsync(
            buyer.Value,
            snapshot.PayableAmount,
            snapshot.Currency,
            cancellationToken);

        return new StorefrontWalletQuoteDto(
            CheckoutId: null,
            quote.WalletBalance,
            quote.MaxUsable,
            quote.RemainingPayable,
            walletAvailable && quote.CanPayFullyWithWallet,
            quote.Currency,
            MixedTenderDeferred: true,
            ManualCardToCardEnabled: PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Manual, _catalog),
            CartId: snapshot.CartId,
            CartVersion: snapshot.CartVersion,
            PayableAmount: snapshot.PayableAmount,
            CartQuoteStatus: cart.Status.ToString(),
            WalletEligible: walletAvailable);
    }

    public async Task<StorefrontPaymentMethodsDto> ListPaymentMethodsAsync(CancellationToken cancellationToken, Guid? languageId = null, Guid? fallbackLanguageId = null, string? culture = null)
    {
        var active = await _methods.ListAsync(activeOnly: true, cancellationToken).ConfigureAwait(false);
        var methods = new List<StorefrontPaymentMethodOptionDto>();
        string? walletLabel = null;
        Guid? walletMethodId = null;
        var persian = culture?.StartsWith("fa", StringComparison.OrdinalIgnoreCase) == true;
        static string LocalizedName(Tooba.Payment.Domain.Aggregates.PaymentMethod method, Guid? languageId, Guid? fallbackId) =>
            method.Translations.FirstOrDefault(row => row.LanguageId == languageId)?.Name
            ?? method.Translations.FirstOrDefault(row => row.LanguageId == fallbackId)?.Name ?? method.Name;
        foreach (var method in active.Where(method => PaymentMethodAvailability.IsSelectable(method, _catalog)
            && PaymentMethodAvailability.IsSelectable(active, method.Code, _catalog)))
        {
            // Only the stable codes with an existing executable adapter are offered. A newly
            // created reference row does not create gateway/manual/wallet execution by itself.
            if (string.Equals(method.Code, PaymentProviderCodes.GatewayCatalog, StringComparison.OrdinalIgnoreCase))
            {
                methods.Add(new(method.Code, method.Name, "پرداخت آنلاین از طریق درگاه", LocalizedName(method, languageId, fallbackLanguageId), persian ? "پرداخت آنلاین از طریق درگاه" : "Online gateway payment") { PaymentMethodId = method.PaymentMethodId });
            }
            else if (string.Equals(method.Code, PaymentProviderCodes.Manual, StringComparison.OrdinalIgnoreCase))
            {
                methods.Add(new(method.Code, method.Name, "پرداخت دستی؛ سفارش پس از تأیید واریز توسط فروشگاه تکمیل می‌شود", LocalizedName(method, languageId, fallbackLanguageId), persian ? "پرداخت دستی؛ سفارش پس از تأیید واریز توسط فروشگاه تکمیل می‌شود" : "Manual payment; order completion follows deposit confirmation") { PaymentMethodId = method.PaymentMethodId });
            }
            else if (string.Equals(method.Code, PaymentProviderCodes.Wallet, StringComparison.OrdinalIgnoreCase))
            {
                walletLabel = LocalizedName(method, languageId, fallbackLanguageId);
                walletMethodId = method.PaymentMethodId;
            }
        }

        return new StorefrontPaymentMethodsDto(
            methods,
            PaymentMethodAvailability.IsSelectable(active, PaymentProviderCodes.Manual, _catalog),
            _catalog.ManualProofRequirement,
            _catalog.ManualPaymentInstructions,
            walletLabel) { WalletMethodId = walletMethodId };
    }

    public async Task<StorefrontPaymentInitiationDto> InitiateAsync(
        Guid checkoutId,
        Guid cartId,
        string? guestSecret,
        string idempotencyKey,
        bool useWallet,
        string? providerCodeOverride,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        await _actorPolicy.EnsureCheckoutActorAsync(cancellationToken);
        var checkout = await _checkouts.GetForMutationAsync(checkoutId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);

        var active = await _methods.ListAsync(activeOnly: true, cancellationToken);
        // Preserve the legacy direct endpoint's explicit default selection, but never bypass an inactive reference.
        // Order pre-commit still requires an explicit selector through IPaymentProviderSelectionPort.
        var selector = !useWallet && string.IsNullOrWhiteSpace(providerCodeOverride)
            ? PaymentProviderCodes.GatewayCatalog : providerCodeOverride;
        var selection = PaymentMethodAvailability.Resolve(active, _catalog, selector, useWallet)
            ?? throw new ContractOperationException(PaymentErrorCodes.MethodUnavailable);
        var providerCode = selection.CanonicalProviderCode;
        var actor = ResolvePaymentActor(authenticatedUserId);
        if (useWallet)
        {
            var quote = await _wallets.QuoteForPayableAsync(
                actor,
                checkout.PayableAmount,
                checkout.Currency,
                cancellationToken);
            if (!quote.CanPayFullyWithWallet || quote.RemainingPayable > 0)
                throw new ContractOperationException(PaymentErrorCodes.WalletMixedDeferred);
        }

        var initiated = await _payments.InitiateAsync(
            new InitiatePaymentCommand(
                checkout.CheckoutId,
                actor,
                null,
                idempotencyKey,
                providerCode),
            cancellationToken);

        if (PaymentProviderCodes.IsWallet(initiated.ProviderCode)
            && initiated.Status != PaymentStatus.Succeeded)
        {
            var verified = await _payments.VerifyAsync(
                new VerifyPaymentCommand(
                    initiated.PaymentId,
                    initiated.AttemptId,
                    initiated.ProviderRequestReference,
                    true),
                cancellationToken);
            _logger.LogInformation(
                "Storefront wallet payment verified immediately. CheckoutId={CheckoutId} PaymentId={PaymentId} Status={Status} NewlySucceeded={NewlySucceeded}",
                checkout.CheckoutId,
                verified.PaymentId,
                verified.Status,
                verified.NewlySucceeded);

            var after = await _payments.GetAsync(initiated.PaymentId, actor, null, cancellationToken)
                ?? throw new ContractOperationException(PaymentErrorCodes.Missing);

            return new StorefrontPaymentInitiationDto(
                after.PaymentId,
                initiated.AttemptId,
                checkout.CheckoutId,
                after.Status.ToString(),
                after.ProviderCode,
                initiated.ProviderRequestReference,
                RedirectUrl: $"/payment/result?checkoutId={checkout.CheckoutId:D}&paymentId={after.PaymentId:D}",
                after.Amount,
                after.Currency,
                RequiresPspRedirect: false);
        }

        if (PaymentProviderCodes.IsManual(initiated.ProviderCode))
        {
            return new StorefrontPaymentInitiationDto(
                initiated.PaymentId,
                initiated.AttemptId,
                checkout.CheckoutId,
                initiated.Status.ToString(),
                initiated.ProviderCode,
                initiated.ProviderRequestReference,
                RedirectUrl: $"/payment/result?checkoutId={checkout.CheckoutId:D}&paymentId={initiated.PaymentId:D}&awaitingManual=1",
                initiated.Amount,
                initiated.Currency,
                RequiresPspRedirect: false);
        }

        var redirect = string.IsNullOrWhiteSpace(initiated.RedirectUrl)
            ? "/payment/sandbox"
            : initiated.RedirectUrl;
        if (!redirect.Contains("checkoutId=", StringComparison.Ordinal))
        {
            redirect += (redirect.Contains('?', StringComparison.Ordinal) ? "&" : "?")
                + "checkoutId=" + checkout.CheckoutId.ToString("D");
        }

        _logger.LogInformation(
            "Storefront payment initiated. CheckoutId={CheckoutId} PaymentId={PaymentId} Amount={Amount} Currency={Currency}",
            checkout.CheckoutId,
            initiated.PaymentId,
            initiated.Amount,
            initiated.Currency);

        return new StorefrontPaymentInitiationDto(
            initiated.PaymentId,
            initiated.AttemptId,
            checkout.CheckoutId,
            initiated.Status.ToString(),
            initiated.ProviderCode,
            initiated.ProviderRequestReference,
            redirect,
            initiated.Amount,
            initiated.Currency,
            RequiresPspRedirect: true);
    }

    public async Task<StorefrontPaymentDto?> GetAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        _ = cartId;
        var actor = ResolvePaymentActor(authenticatedUserId);
        var payment = await _payments.GetAsync(paymentId, actor, null, cancellationToken);
        if (payment is null)
            return null;

        var checkout = await _checkouts.GetOwnedForPaymentResultAsync(
            payment.CheckoutId,
            guestSecret,
            authenticatedUserId,
            cancellationToken);
        if (checkout is null)
            throw new ContractOperationException(PaymentErrorCodes.GuestInvalid);

        return MapPaymentPage(payment, checkout);
    }

    public async Task<StorefrontSandboxContextDto> GetSandboxContextAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        if (!_catalog.IsSandboxSimulatorEnabled())
            throw new ContractOperationException(PaymentErrorCodes.SandboxUnavailable);

        var payment = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        var checkout = await _checkouts.GetOwnedAsync(payment.CheckoutId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        var orderNumber = checkout.OrderNumber
            ?? checkout.CheckoutId.ToString("N")[..12];
        return new StorefrontSandboxContextDto(
            payment.PaymentId,
            payment.CheckoutId,
            _catalog.StoreDisplayName,
            orderNumber,
            payment.Amount,
            payment.Currency,
            "درگاه بانکی (آزمایشی)",
            Sandbox: true);
    }

    public async Task<StorefrontPaymentDto> CompleteSandboxAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Guid attemptId,
        string providerRequestReference,
        string outcome,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        if (!_catalog.IsSandboxSimulatorEnabled())
            throw new ContractOperationException(PaymentErrorCodes.SandboxUnavailable);

        _ = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);

        var successRequested = string.Equals(outcome, "success", StringComparison.OrdinalIgnoreCase);
        if (!successRequested)
            _catalog.MarkSandboxDecline(providerRequestReference);

        var verified = await _payments.VerifyAsync(
            new VerifyPaymentCommand(paymentId, attemptId, providerRequestReference, successRequested),
            cancellationToken);

        _logger.LogInformation(
            "Storefront sandbox payment verified. PaymentId={PaymentId} Status={Status} NewlySucceeded={NewlySucceeded} Duplicate={Duplicate}",
            verified.PaymentId,
            verified.Status,
            verified.NewlySucceeded,
            !verified.NewlySucceeded && string.Equals(verified.Status.ToString(), "Succeeded", StringComparison.Ordinal));

        return await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
    }

    public async Task<Guid> UploadManualProofAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Stream stream,
        string fileName,
        string contentType,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        _ = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        var actor = ResolvePaymentActor(authenticatedUserId);
        var mediaAssetId = await _media.UploadAsync(stream, fileName, contentType, actor, cancellationToken);
        await _payments.RegisterProofAssetAsync(paymentId, actor, null, mediaAssetId, cancellationToken);
        return mediaAssetId;
    }

    public async Task<StorefrontPaymentDto> SubmitManualEvidenceAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        string transferReference,
        Guid? proofMediaAssetId,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        var opened = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        if (string.Equals(opened.Status, "Succeeded", StringComparison.Ordinal)
            || await _payments.HasSucceededPaymentForCheckoutAsync(opened.CheckoutId, cancellationToken))
        {
            throw new ContractOperationException(PaymentErrorCodes.AlreadySucceeded);
        }

        var requirement = _catalog.ManualProofRequirement;
        if (requirement.Equals("Required", StringComparison.OrdinalIgnoreCase) && proofMediaAssetId is null)
            throw new ContractOperationException(PaymentErrorCodes.ProofRequired);

        if (requirement.Equals("Disabled", StringComparison.OrdinalIgnoreCase))
            proofMediaAssetId = null;

        var actor = ResolvePaymentActor(authenticatedUserId);
        await _payments.SubmitManualEvidenceAsync(
            paymentId,
            actor,
            null,
            transferReference,
            proofMediaAssetId,
            cancellationToken);

        var reviewExpiresAt = _clock.UtcNow.AddHours(_catalog.ManualPaymentReviewHoldHours);
        var payment = await _payments.GetAsync(paymentId, actor, null, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        await _orderPayments.PromoteReservationsForManualPaymentReviewAsync(
            payment.CheckoutId,
            reviewExpiresAt,
            cancellationToken);

        return await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
    }

    public async Task<StorefrontPaymentDto> RetryManualAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        var current = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        if (string.Equals(current.Status, "Succeeded", StringComparison.Ordinal)
            || await _payments.HasSucceededPaymentForCheckoutAsync(current.CheckoutId, cancellationToken))
        {
            throw new ContractOperationException(PaymentErrorCodes.AlreadySucceeded);
        }

        await _payments.RetryManualAfterRejectionAsync(
            paymentId,
            ResolvePaymentActor(authenticatedUserId),
            null,
            cancellationToken);
        return await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
    }

    public async Task<StorefrontPaymentDto> RetryUnpaidAsync(
        Guid paymentId,
        Guid cartId,
        string? guestSecret,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        var page = await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
        if (string.Equals(page.Status, "Succeeded", StringComparison.Ordinal)
            || await _payments.HasSucceededPaymentForCheckoutAsync(page.CheckoutId, cancellationToken))
        {
            throw new ContractOperationException(PaymentErrorCodes.AlreadySucceeded);
        }

        await RetryUnpaidCoreAsync(paymentId, page.CheckoutId, page.Status, authenticatedUserId, cancellationToken);
        return await GetAsync(paymentId, cartId, guestSecret, authenticatedUserId, cancellationToken)
            ?? throw new ContractOperationException(PaymentErrorCodes.Missing);
    }

    public async Task RetryUnpaidCoreAsync(
        Guid paymentId,
        Guid checkoutId,
        string? paymentStatus,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _supply.EnsureRetrySupplyAsync(checkoutId, cancellationToken);
        }
        catch (ContractOperationException ex) when (PaymentErrorCodes.IsKnown(ex.Code))
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ContractOperationException)
        {
            throw new ContractOperationException(PaymentErrorCodes.UnpaidSupplyUnavailable);
        }

        if (string.Equals(paymentStatus, "Expired", StringComparison.OrdinalIgnoreCase))
        {
            await _expiry.ReopenExpiredForRetryAsync(
                paymentId,
                ResolvePaymentActor(authenticatedUserId),
                null,
                cancellationToken);
        }
    }

    private StorefrontPaymentDto MapPaymentPage(
        PaymentSnapshot payment,
        CheckoutPaymentAccessSnapshot checkout)
    {
        var history = (payment.EvidenceHistory ?? [])
            .Select(x => new StorefrontManualEvidenceHistoryDto(
                x.AttemptId,
                x.AttemptStatus.ToString(),
                x.CustomerTransferReference,
                x.ProofMediaAssetId,
                x.EvidenceSubmittedAt,
                x.FailureCode))
            .ToArray();
        var manual = PaymentProviderCodes.IsManual(payment.ProviderCode);
        var succeeded = payment.Status == PaymentStatus.Succeeded;
        var canSubmit = !succeeded
            && manual
            && payment.Status == PaymentStatus.Pending
            && payment.EvidenceSubmittedAt is null;
        var canRetry = !succeeded && manual && payment.Status == PaymentStatus.Failed;
        var canRetryUnpaid = !succeeded && payment.Status == PaymentStatus.Expired;
        return new StorefrontPaymentDto(
            payment.PaymentId,
            payment.CheckoutId,
            payment.Amount,
            payment.Currency,
            payment.Status.ToString(),
            payment.ProviderCode,
            payment.Allocations
                .Select(x => new StorefrontPaymentAllocationDto(
                    x.SellerOrderId,
                    x.AllocatedAmount,
                    x.Currency,
                    x.TargetKind.ToString()))
                .ToArray(),
            payment.CustomerTransferReference,
            payment.ProofMediaAssetId,
            payment.EvidenceSubmittedAt,
            checkout.OrderNumber,
            _catalog.ManualProofRequirement,
            _catalog.ManualPaymentInstructions,
            canSubmit,
            canRetry,
            history,
            canRetryUnpaid);
    }
}

