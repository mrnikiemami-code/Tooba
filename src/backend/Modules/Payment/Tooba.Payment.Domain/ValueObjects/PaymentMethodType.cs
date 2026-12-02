namespace Tooba.Payment.Domain.ValueObjects;

/// <summary>
/// Supported execution families for a payment method reference row. The reference row never
/// replaces the gateway/provider adapter: it only declares which already-supported execution
/// family the method belongs to.
/// </summary>
public enum PaymentMethodType
{
    /// <summary>Redirect/online gateway execution.</summary>
    Gateway = 0,

    /// <summary>Manual card-to-card / deposit confirmation.</summary>
    Manual = 1,

    /// <summary>Wallet balance execution.</summary>
    Wallet = 2,
}
