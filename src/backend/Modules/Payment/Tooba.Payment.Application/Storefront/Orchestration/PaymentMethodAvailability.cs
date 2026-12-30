using Tooba.Payment.Application.Ports;
using Tooba.Payment.Contracts.Storefront;
using Tooba.Payment.Domain.Aggregates;

namespace Tooba.Payment.Application.Storefront.Orchestration;

/// <summary>Single Payment-owned decision for new selections. A reference row is necessary, not sufficient: existing execution capability is also required.</summary>
public static class PaymentMethodAvailability
{
    public static bool IsSelectable(PaymentMethod method, IPaymentGatewayCatalogPort catalog) =>
        method.IsActive && (method.Code switch
        {
            PaymentProviderCodes.GatewayCatalog =>
                catalog.IsOnlineGatewayOffered() && !string.IsNullOrWhiteSpace(catalog.DefaultProvider),
            PaymentProviderCodes.Manual => catalog.ManualCardToCardEnabled,
            PaymentProviderCodes.Wallet => true,
            _ => false,
        });

    public static bool IsSelectable(IEnumerable<PaymentMethod> methods, string code, IPaymentGatewayCatalogPort catalog) =>
        FindSelectableMethod(methods, code, catalog) is not null;

    private static PaymentMethod? FindSelectableMethod(
        IEnumerable<PaymentMethod> methods, string code, IPaymentGatewayCatalogPort catalog)
    {
        var matches = methods.Where(method => string.Equals(method.Code, code, StringComparison.OrdinalIgnoreCase)
            && IsSelectable(method, catalog)).Take(2).ToArray();
        return matches.Length == 1 && matches[0].PaymentMethodId != Guid.Empty ? matches[0] : null;
    }

    public static StorefrontProviderSelection? Resolve(
        IEnumerable<PaymentMethod> methods, IPaymentGatewayCatalogPort catalog, string? requestedProviderCode, bool useWallet)
    {
        var selector = requestedProviderCode?.Trim() ?? string.Empty;
        var code = useWallet ? PaymentProviderCodes.Wallet : selector.ToLowerInvariant();
        // Wallet is selected through its existing wallet flag, not an arbitrary provider override.
        if (!useWallet && code == PaymentProviderCodes.Wallet) return null;
        var method = FindSelectableMethod(methods, code, catalog);
        if (method is null) return null;
        var provider = code == PaymentProviderCodes.GatewayCatalog ? catalog.DefaultProvider.Trim() : code;
        return new StorefrontProviderSelection(selector, provider) { PaymentMethodId = method.PaymentMethodId };
    }
}
