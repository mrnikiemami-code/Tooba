namespace Tooba.Payment.Contracts.FinancialLifecycle;

/// <summary>Original H0/H2 locator only. Never accepts an amount, allocation, route or an actor from the browser.</summary>
public sealed record PaymentV2InitiationLookup(Guid CheckoutId, Guid OperationId, Guid IntentId, Guid ClaimId,
    Guid CartId, Guid PaymentMethodId, string AcceptedSnapshotFingerprint);

/// <summary>Authenticated Order-primary snapshot, including the entire accepted consideration vector.
/// Read-only; this fact does not approve a new debit or prove a current stock hold.</summary>
public sealed record PaymentV2PayableMaterial(PaymentV2InitiationLookup Lookup, Guid ActorUserId, Guid StoreId,
    string Currency, int CurrencyScale, long PayableMinor, IReadOnlyList<PaymentV2SellerAllocation> Sellers);

/// <summary>Owner read must prove original committed H2, buyer, cart conversion and process. No legacy fallback.</summary>
public interface IOrderPaymentV2PayableReader
{
    Task<PaymentV2PayableMaterial?> ReadOriginalAsync(PaymentV2InitiationLookup lookup, CancellationToken token);
}

/// <summary>Independent live authority for the exact original operation and current stock/finality gates.
/// Only an approved D01 route may be represented here. Not a client-facing contract, and not approval from H2 alone.</summary>
public sealed record PaymentV2DispatchAuthority(PaymentV2InitiationLookup Lookup, Guid ActorUserId, Guid StoreId,
    string ProviderCode, string PolicyReference, DateTimeOffset ValidUntil);

public interface IPaymentV2DispatchAuthorityReader
{
    Task<PaymentV2DispatchAuthority?> ReadApprovedAsync(PaymentV2InitiationLookup lookup, CancellationToken token);
}

public enum PaymentV2InitiationState
{
    Prepared = 1,
    DispatchClaimed = 2,
    ProviderRecorded = 3
}

/// <summary>DispatchClaimed without ProviderRecorded is indeterminate even if the process died before dispatch.
/// The only allowed recovery is the original owner operation. No second debit or inferred failure.</summary>
public sealed record PaymentV2InitiationReceipt(PaymentV2InitiationLookup Lookup, Guid PaymentId, Guid AttemptId,
    PaymentV2InitiationState State, string ProviderCode, string? ProviderRequestReference, string? RedirectUrl = null, DateTimeOffset? RedirectExpiresAt = null);

public interface IPaymentV2InitiationPort
{
    Task<PaymentV2InitiationReceipt?> StartAsync(PaymentV2InitiationLookup lookup, CancellationToken token);
    Task<PaymentV2InitiationReceipt?> ReadAsync(PaymentV2InitiationLookup lookup, CancellationToken token);
}
