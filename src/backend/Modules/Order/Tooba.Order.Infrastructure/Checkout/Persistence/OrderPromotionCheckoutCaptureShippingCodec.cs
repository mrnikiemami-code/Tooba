using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Domain.Checkout;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>
/// H0 durable capture adapter for the existing immutable Shipping owner evidence. The S15 public
/// payable fingerprint serializer stays unchanged. Restore every field through the canonical Domain
/// constructors; never deserialize into private EF state or resolve a current carrier quote.
/// </summary>
internal sealed class OrderPromotionCheckoutCaptureShippingCodec : JsonConverter<ShippingGroupAcceptedEvidence>
{
    public override ShippingGroupAcceptedEvidence Read(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options)
    {
        var wire = JsonSerializer.Deserialize<EvidenceWire>(ref reader, options)
            ?? throw new JsonException("Missing original shipping evidence.");
        if (wire.Owner is null) throw new JsonException("Missing original shipping owner.");
        return ShippingGroupAcceptedEvidence.Create(wire.SnapshotId, wire.DraftId, wire.SourceRevision,
            wire.FormatVersion, wire.SelectionVersion, wire.Owner.Restore(), wire.AreaGroupId, wire.RateRowId,
            wire.ShippingTypeId, wire.FreightAmount, wire.PackagingAmount, wire.Currency,
            wire.PayableAtCheckoutAmount, wire.CarrierCollectAmount, wire.ReceivingDate, wire.ReceivingOpenTicks,
            wire.ReceivingCloseTicks, wire.ReceivingTimeZone, wire.MinimumDeliveryDays, wire.MaximumDeliveryDays,
            wire.CarrierQuote?.Restore(), wire.PlannedDispatch?.Restore());
    }

    public override void Write(Utf8JsonWriter writer, ShippingGroupAcceptedEvidence value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, EvidenceWire.From(value), options);

    private sealed record OwnerWire(ShippingGroupOwnerKind Kind, string? TenantKey, Guid? SellerPartyId)
    {
        internal static OwnerWire From(ShippingGroupOwner value) => new(value.Kind, value.TenantKey, value.SellerPartyId);
        internal ShippingGroupOwner Restore() => ShippingGroupOwner.Restore(Kind, TenantKey, SellerPartyId);
    }

    private sealed record EvidenceWire(Guid SnapshotId, Guid DraftId, long SourceRevision, int FormatVersion,
        long SelectionVersion, OwnerWire Owner, Guid AreaGroupId, Guid RateRowId, Guid? ShippingTypeId,
        decimal FreightAmount, decimal PackagingAmount, string Currency, decimal PayableAtCheckoutAmount,
        decimal CarrierCollectAmount, DateOnly ReceivingDate, long ReceivingOpenTicks, long ReceivingCloseTicks,
        string ReceivingTimeZone, int? MinimumDeliveryDays, int? MaximumDeliveryDays, CarrierWire? CarrierQuote,
        DispatchWire? PlannedDispatch)
    {
        internal static EvidenceWire From(ShippingGroupAcceptedEvidence value) =>
            new(value.SnapshotId, value.DraftId, value.SourceRevision, value.FormatVersion, value.SelectionVersion,
                OwnerWire.From(value.Owner), value.AreaGroupId, value.RateRowId, value.ShippingTypeId,
                value.FreightAmount, value.PackagingAmount, value.Currency, value.PayableAtCheckoutAmount,
                value.CarrierCollectAmount, value.ReceivingDate, value.ReceivingOpenTicks, value.ReceivingCloseTicks,
                value.ReceivingTimeZone, value.MinimumDeliveryDays, value.MaximumDeliveryDays,
                value.CarrierQuote is { } carrier ? CarrierWire.From(carrier) : null,
                value.PlannedDispatch is { } dispatch ? DispatchWire.From(dispatch) : null);
    }

    private sealed record CarrierWire(string ProviderCode, Guid AccountId, int ConfigurationVersion, string ServiceCode,
        string QuoteInputIdentity, string Currency, decimal FinalAmount, decimal TransportationAmount, decimal TaxAmount,
        decimal PackagingAmount, decimal PickupAmount, decimal DeliveryAmount, DateTimeOffset IssuedAtUtc,
        DateTimeOffset FreshUntilUtc, string OriginLocationCode, string DestinationLocationCode, decimal WeightGrams,
        decimal DeclaredValue, decimal LengthCentimeters, decimal WidthCentimeters, decimal HeightCentimeters,
        string? ProviderReference)
    {
        internal static CarrierWire From(ShippingGroupAcceptedCarrierQuote value) => new(value.ProviderCode, value.AccountId,
            value.ConfigurationVersion, value.ServiceCode, value.QuoteInputIdentity, value.Currency, value.FinalAmount,
            value.TransportationAmount, value.TaxAmount, value.PackagingAmount, value.PickupAmount, value.DeliveryAmount,
            value.IssuedAtUtc, value.FreshUntilUtc, value.OriginLocationCode, value.DestinationLocationCode, value.WeightGrams,
            value.DeclaredValue, value.LengthCentimeters, value.WidthCentimeters, value.HeightCentimeters, value.ProviderReference);

        internal ShippingGroupAcceptedCarrierQuote Restore() => ShippingGroupAcceptedCarrierQuote.Create(ProviderCode,
            AccountId, ConfigurationVersion, ServiceCode, QuoteInputIdentity, Currency, FinalAmount, TransportationAmount,
            TaxAmount, PackagingAmount, PickupAmount, DeliveryAmount, IssuedAtUtc, FreshUntilUtc, OriginLocationCode,
            DestinationLocationCode, WeightGrams, DeclaredValue, LengthCentimeters, WidthCentimeters, HeightCentimeters,
            ProviderReference);
    }

    private sealed record DispatchWire(DateOnly HandoffDate, long HandoffOpenTicks, long HandoffCloseTicks,
        string HandoffTimeZone, int TransportWorkingDays, int PolicyVersion, Guid ScheduleSnapshotId,
        long ScheduleSourceRevision, DateTimeOffset? PreparationStartUtc, DateTimeOffset? TransferDepartureUtc,
        DateTimeOffset? HandoffDeadlineUtc, int? PreparationMinutes, int? HandoffMinutes)
    {
        internal static DispatchWire From(ShippingGroupPlannedDispatch value) => new(value.HandoffDate,
            value.HandoffOpenTicks, value.HandoffCloseTicks, value.HandoffTimeZone, value.TransportWorkingDays,
            value.PolicyVersion, value.ScheduleSnapshotId, value.ScheduleSourceRevision, value.PreparationStartUtc,
            value.TransferDepartureUtc, value.HandoffDeadlineUtc, value.PreparationMinutes, value.HandoffMinutes);

        internal ShippingGroupPlannedDispatch Restore() => ShippingGroupPlannedDispatch.Create(HandoffDate,
            HandoffOpenTicks, HandoffCloseTicks, HandoffTimeZone, TransportWorkingDays, PolicyVersion,
            ScheduleSnapshotId, ScheduleSourceRevision, PreparationStartUtc, TransferDepartureUtc,
            HandoffDeadlineUtc, PreparationMinutes, HandoffMinutes);
    }
}
