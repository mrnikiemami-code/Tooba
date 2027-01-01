using Tooba.Payment.Contracts.FinancialLifecycle;

namespace Tooba.Payment.Infrastructure.Persistence;

/// <summary>Payment-primary original operation and attempt identity, persisted before any dispatch.
/// Only state and the provider receipt can transition; accepted material and owner routing are immutable.</summary>
internal sealed class PaymentV2InitiationRow
{
    public Guid OperationId { get; init; }
    public Guid CheckoutId { get; init; }
    public Guid PaymentId { get; init; }
    public Guid AttemptId { get; init; }
    public Guid PaymentMethodId { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid StoreId { get; init; }
    public string ProviderCode { get; init; } = string.Empty;
    public string PolicyReference { get; init; } = string.Empty;
    public string Payload { get; init; } = string.Empty;
    public string PayloadFingerprint { get; init; } = string.Empty;
    public PaymentV2InitiationState State { get; set; }
    public DateTimeOffset PreparedAt { get; init; }
    public DateTimeOffset? DispatchClaimedAt { get; set; }
    public string? ProviderRequestReference { get; set; }
    public DateTimeOffset? ProviderRecordedAt { get; set; }
    public string? RedirectUrl { get; set; }
    public DateTimeOffset? RedirectExpiresAt { get; set; }
}
