using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Schema-2 accepted capture envelope, only for the owning explicit command and primary store.
/// CapturedAt comes from the trusted owner clock before any reserve. This is not an accepted-plan signature,
/// reservation, checkout, payment, or authority to execute on its own.</summary>
internal sealed record OrderPromotionCheckoutCaptureEnvelope(int SchemaVersion,
    OrderPromotionCheckoutAcceptanceBinding Binding, StorefrontPromotionAcceptanceQuoteCapture Capture,
    DateTimeOffset CapturedAt)
{
    public override string ToString() => nameof(OrderPromotionCheckoutCaptureEnvelope);
}

/// <summary>Exact original UTF-8 text and fingerprint. Store as text without JSONB reformatting; never log Payload.</summary>
internal sealed record EncodedOrderPromotionCheckoutCapture(string Payload, string Fingerprint)
{
    public override string ToString() => nameof(EncodedOrderPromotionCheckoutCapture);
}

/// <summary>
/// H0 storage/recovery codec. Original write must occur once in the owning primary transaction before
/// external reserve. Expected fingerprint on recovery must come from the independently persisted
/// original row, not from the JSON payload, and the reader must independently verify row scope/actor/key.
/// This codec does not sign, authorize, reprice, reserve, read any owner or initiate a payment.
/// </summary>
internal static class OrderPromotionCheckoutCaptureCodec
{
    internal const int SchemaVersion = 2;
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        Converters = { new OrderPromotionCheckoutCaptureShippingCodec() }
    };

    /// <summary>Encode the original owner-created material only. maxBytes is an owner-configured budget,
    /// not a limit supplied by the client. Do not use Encode to backfill a missing original capture.</summary>
    internal static EncodedOrderPromotionCheckoutCapture? Encode(OrderPromotionCheckoutCaptureEnvelope envelope, int maxBytes)
    {
        if (maxBytes <= 0) return null;
        try
        {
            if (!Valid(envelope)) return null;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, Json);
            if (bytes.Length == 0 || bytes.Length > maxBytes) return null;
            return new(Encoding.UTF8.GetString(bytes), Digest(bytes));
        }
        catch (Exception ex) when (Rejected(ex)) { return null; }
    }

    /// <summary>Read exact original capture, including after its quote validity expires. No fresh quote or new
    /// authority is implied; caller must decide recovery-only from the durable operation and current owner facts.</summary>
    internal static OrderPromotionCheckoutCaptureEnvelope? Decode(string payload, string originalFingerprint,
        int maxBytes)
    {
        if (!Hex(originalFingerprint) || maxBytes <= 0 || string.IsNullOrEmpty(payload)
            || payload.Length > maxBytes || Encoding.UTF8.GetByteCount(payload) > maxBytes) return null;
        try
        {
            var bytes = Encoding.UTF8.GetBytes(payload);
            if (Digest(bytes) != originalFingerprint) return null;
            var envelope = JsonSerializer.Deserialize<OrderPromotionCheckoutCaptureEnvelope>(bytes, Json);
            if (envelope is null || !Valid(envelope)) return null;
            // Original writer always emits all fields in one schema-2 format. Re-encoding only for
            // equality (not storing a new hash) detects duplicate/missing/unmapped/noncanonical fields,
            // including a private Shipping value that failed to restore byte-exactly.
            return JsonSerializer.SerializeToUtf8Bytes(envelope, Json).AsSpan().SequenceEqual(bytes) ? envelope : null;
        }
        catch (Exception ex) when (Rejected(ex)) { return null; }
    }

    private static bool Valid(OrderPromotionCheckoutCaptureEnvelope envelope)
    {
        if (envelope is null || envelope.SchemaVersion != SchemaVersion
            || envelope.Binding is not { Key: not null, Scope: not null, Selections: not null } binding
            || envelope.Capture is not { Identity: not null, Payable: not null, Delivery: not null } capture
            || capture.SchemaVersion != SchemaVersion || capture.PaidLines is null || capture.ShippingGroups is null
            || capture.NonShippablePaidLineIds is null || capture.GiftSelections is null
            || binding.Selections.Gifts is null || binding.Selections.Payment is not { } payment)
            return false;
        var identity = capture.Identity;
        var key = binding.Key;
        if (new[] { key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId, key.CartId }.Any(x => x == Guid.Empty)
            || !Id(binding.ActorUserId) || binding.ActorUserId != capture.ActorUserId
            || !Id(binding.Scope.StoreId) || !Text(binding.Scope.DeploymentId) || !Text(binding.Scope.Edition)
            || !Text(capture.Market) || binding.Scope.Market != capture.Market
            || key.CartId != identity.CartId || binding.CartVersion != identity.CartVersion || binding.CartVersion < 0
            || !Text(binding.IdempotencyKey) || !Text(binding.ProposalId) || binding.ProposalId != identity.ProposalId
            || binding.ProposalMaterialFingerprint != identity.MaterialFingerprint
            || !Reference(binding.AcceptanceReference) || !Hex(binding.PayableFingerprint)
            || binding.PayableFingerprint != capture.Payable.Fingerprint || binding.QuoteValidUntil != capture.Payable.ValidUntil
            || binding.QuoteValidUntil != identity.ValidUntil || envelope.CapturedAt == default
            || envelope.CapturedAt.Offset != TimeSpan.Zero || envelope.CapturedAt < identity.ValidFrom
            || envelope.CapturedAt >= identity.ValidUntil
            || capture.CartExpiresAt is { } cartExpiry && envelope.CapturedAt >= cartExpiry
            || binding.Currency != identity.Currency || !Text(binding.Currency) || binding.CurrencyScale != identity.CurrencyScale
            || identity.CurrencyScale is < 0 or > 4 || binding.IsNoEligible != capture.IsNoEligible
            || identity.PolicyVersion <= 0 || identity.Generation <= 0 || !Text(identity.PolicyFingerprint)
            || !Enum.IsDefined(capture.OwnerRounding)
            || !Id(payment.MethodId) || payment.MethodId != identity.PaymentMethodId || payment.Currency != identity.Currency
            || identity.ShippingSelectionRevision is not long revision || revision <= 0
            || binding.Selections.ShippingSelectionRevision != revision
            || binding.Selections.ProtectedCouponReference != capture.ProtectedCouponReference
            || capture.IsNoEligible && capture.GiftSelections.Count != 0)
            return false;

        if (capture.GiftSelections.Any(x => x is null) || binding.Selections.Gifts.Any(x => x is null)) return false;
        var originalGifts = capture.GiftSelections.Select(g => new OrderPromotionGiftChoice(g.CampaignId, g.RevisionId,
            g.TermsFingerprint, g.BenefitId, g.RowId, g.EffectiveCommitmentId, g.CompositionFingerprint)).ToHashSet();
        if (originalGifts.Count != capture.GiftSelections.Count || originalGifts.Count != binding.Selections.Gifts.Count
            || !originalGifts.SetEquals(binding.Selections.Gifts) || binding.Selections.Gifts.ToHashSet().Count != originalGifts.Count)
            return false;

        // Reproduce the SAME S15 payable identity from the retained typed source, not from fresh owner reads.
        // Membership/original/net/tax are checked for strict completeness before hashing. Actual H1/H2 authority
        // and lifecycle admission remain separate, including Tax D02 and true inventory/financial proofs.
        var sourceLines = new Dictionary<Guid, StorefrontPromotionCapturedPaidLine>(capture.PaidLines.Count);
        if (capture.PaidLines.Count == 0) return false;
        foreach (var line in capture.PaidLines)
            if (line is null || !Id(line.CartLineId) || !sourceLines.TryAdd(line.CartLineId, line)
                || !Id(line.SellerPartyId) || !Id(line.OfferId) || !Id(line.CatalogVariantId) || !Id(line.PriceId)
                || line.Quantity <= 0 || line.QuantityPrecision is < 0 or > 6 || line.UnitAmount < 0
                || line.OriginalMinor < 0 || line.NetMinor < 0 || line.NetMinor > line.OriginalMinor
                || capture.IsNoEligible && line.NetMinor != line.OriginalMinor
                || !Id(line.TaxRuleId) || line.TaxRate < 0 || line.TaxMinor < 0
                || line.TaxOutcome is not ("Taxable" or "Exempt" or "ZeroRated")
                || (line.TaxOutcome is "Exempt" or "ZeroRated") && line.TaxMinor != 0)
                return false;
        var assigned = new HashSet<Guid>();
        var groupIds = new HashSet<Guid>();
        var factor = 1m;
        for (var i = 0; i < identity.CurrencyScale; i++) factor *= 10m;
        foreach (var group in capture.ShippingGroups)
        {
            if (group is null || group.Plan is not { AcceptedEvidence: not null, CartLineIds: not null } plan
                || !Id(plan.ShippingGroupId) || !groupIds.Add(plan.ShippingGroupId) || !Id(plan.SellerPartyId)
                || plan.Currency != identity.Currency || plan.AcceptedEvidence.Currency != identity.Currency
                || plan.ShippingCharge != plan.AcceptedEvidence.PayableAtCheckoutAmount
                || plan.ShippingCharge * factor != group.OriginalMinor || group.OriginalMinor < 0
                || group.NetMinor < 0 || group.NetMinor > group.OriginalMinor
                || capture.IsNoEligible && group.NetMinor != group.OriginalMinor || plan.CartLineIds.Count == 0
                || plan.AcceptedEvidence.CarrierQuote is { } carrier && (carrier.TaxAmount != 0 || envelope.CapturedAt >= carrier.FreshUntilUtc))
                return false;
            plan.AcceptedEvidence.Owner.EnsureCoherentWithGroupSeller(plan.SellerPartyId);
            plan.AcceptedEvidence.EnsureCoherentWithGroupSchedule(plan.RequestedDeliveryDate);
            foreach (var lineId in plan.CartLineIds)
                if (!assigned.Add(lineId) || !sourceLines.TryGetValue(lineId, out var line)
                    || line.SellerPartyId != plan.SellerPartyId) return false;
        }
        foreach (var lineId in capture.NonShippablePaidLineIds)
            if (!assigned.Add(lineId) || !sourceLines.ContainsKey(lineId)) return false;
        if (assigned.Count != sourceLines.Count || !OrderPromotionOriginalProposalIntegrity.Matches(capture)) return false;

        var basis = new CheckoutDirectory.PromotionPayableBasis(identity, capture.IsNoEligible,
            capture.PaidLines.Select(l => new CheckoutDirectory.PromotionPayableLine(l.CartLineId, l.PriceId,
                l.OriginalMinor, l.NetMinor)).ToArray(),
            capture.ShippingGroups.Select(g => new CheckoutDirectory.PromotionPayableGroup(g.Plan.ShippingGroupId,
                g.Plan.SellerPartyId, g.Plan.CartLineIds, g.OriginalMinor, g.NetMinor)).ToArray());
        var taxRows = capture.PaidLines.Select(l => new CheckoutDirectory.PromotionPayableTaxRow(l.CartLineId,
            l.TaxRuleId, l.TaxOutcome, l.TaxRate, l.TaxMinor)).ToArray();
        var selection = new CheckoutDirectory.PromotionPayableSelection(capture.ProtectedCouponReference,
            capture.GiftSelections, capture.Delivery.CountryId, capture.Delivery.AreaId, capture.Delivery.CityId,
            capture.Delivery.ServiceAreaId, capture.Delivery.SavedAddressId,
            capture.ShippingGroups.Select(g => g.Plan).ToArray());
        var payable = CheckoutDirectory.CreatePromotionPayableView(basis, taxRows, selection);
        return payable == capture.Payable && capture.AcceptedPayableMinor >= 0
            && capture.AcceptedPayableMinor.ToString(CultureInfo.InvariantCulture) == payable.FinalPayableMinor;
    }

    private static bool Id(Guid value) => value != Guid.Empty;
    private static bool Text(string? value) => !string.IsNullOrWhiteSpace(value);
    private static bool Hex(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Reference(string? value) => value is { Length: 68 }
        && value.StartsWith("s15:", StringComparison.Ordinal) && Hex(value[4..]);
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Rejected(Exception ex) => ex is JsonException or NotSupportedException or ArgumentException
        or OverflowException or ContractOperationException;
}
