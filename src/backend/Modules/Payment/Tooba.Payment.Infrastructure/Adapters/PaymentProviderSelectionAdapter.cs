using Tooba.Payment.Application.Ports;
using Tooba.Payment.Application.Storefront.Orchestration;
using Tooba.Payment.Contracts.Storefront;

namespace Tooba.Payment.Infrastructure.Adapters;

/// <summary>Contracts-only selection before Order commit; uses the same Payment-owned decision as initiation.</summary>
public sealed class PaymentProviderSelectionAdapter(IPaymentGatewayCatalogPort catalog, IPaymentMethodStore methods) : IPaymentProviderSelectionPort
{
    /// <summary>Resolves a requested selector through the active Payment-owned method reference.</summary>
    public async Task<StorefrontProviderSelection?> ResolveAsync(
        string? requestedProviderCode,
        bool useWallet,
        CancellationToken cancellationToken)
    {
        var active = await methods.ListAsync(activeOnly: true, cancellationToken).ConfigureAwait(false);
        return PaymentMethodAvailability.Resolve(active, catalog, requestedProviderCode, useWallet);
    }
}

