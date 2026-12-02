using Tooba.Payment.Application.Ports;
using Tooba.Payment.Contracts.Storefront;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;

namespace Tooba.Payment.Application.Storefront.Orchestration;

/// <summary>Single Payment-owned decision for new selections. A reference row is necessary, not sufficient: existing execution capability is also required.</summary>
public static class PaymentMethodAvailability
{
    public static bool IsSelectable(PaymentMethod method, IPaymentGatewayCatalogPort catalog) =>
        method.IsActive && ((method.Code, method.MethodType) switch
        {
            (PaymentProviderCodes.GatewayCatalog, PaymentMethodType.Gateway) =>
                catalog.IsOnlineGatewayOffered() && !string.IsNullOrWhiteSpace(catalog.DefaultProvider),
            (PaymentProviderCodes.Manual, PaymentMethodType.Manual) => catalog.ManualCardToCardEnabled,
            (PaymentProviderCodes.Wallet, PaymentMethodType.Wallet) => true,
            _ => false,
        });

    public static bool IsSelectable(IEnumerable<PaymentMethod> methods, string code, IPaymentGatewayCatalogPort catalog) =>
        methods.Any(method => string.Equals(method.Code, code, StringComparison.OrdinalIgnoreCase) && IsSelectable(method, catalog));

    public static StorefrontProviderSelection? Resolve(
        IEnumerable<PaymentMethod> methods, IPaymentGatewayCatalogPort catalog, string? requestedProviderCode, bool useWallet)
    {
        var selector = requestedProviderCode?.Trim() ?? string.Empty;
        var code = useWallet ? PaymentProviderCodes.Wallet : selector.ToLowerInvariant();
        // Wallet is selected through its existing wallet flag, not an arbitrary provider override.
        if (!useWallet && code == PaymentProviderCodes.Wallet) return null;
        if (!IsSelectable(methods, code, catalog)) return null;
        var provider = code == PaymentProviderCodes.GatewayCatalog ? catalog.DefaultProvider.Trim() : code;
        return new StorefrontProviderSelection(selector, provider);
    }
}
