using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Canonical versioned Order-owned acceptance envelope within the existing immutable JSON column.
/// Old untyped JSON, ambiguous scope or missing acceptance facts never authorize reserve.</summary>
public static class AcceptedPromotionIntentMaterialCodec
{
    public const int Version = 1;
    public const int CouponVersion = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 16, PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static string? Encode(OrderPromotionAcceptedMaterial material)
    {
        if (!Valid(material)) return null;
        var json = JsonSerializer.Serialize(material, Json);
        return json.Length <= 32768 ? json : null;
    }

    // Freeze the one caller-owned collection before any await of an independent owner.
    // The original mutable list cannot change the identity verified by Promotion.
    internal static OrderPromotionAcceptedMaterial? Freeze(OrderPromotionAcceptedMaterial? material)
    {
        if (material?.Selections?.Gifts is not { Count: <= 128 } gifts) return null;
        var frozen = material with { Selections = material.Selections with
            { Gifts = Array.AsReadOnly(gifts.ToArray()) } };
        return Valid(frozen) ? frozen : null;
    }

    /// <summary>Fixed versioned exact scope identity, independently recomputed from durable material.</summary>
    public static string? ScopeIdentity(OrderPromotionIntentScope? scope)
    {
        if (!ValidScope(scope)) return null;
        return "order-promotion-scope-v1:" + Convert.ToHexString(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(scope, Json))).ToLowerInvariant();
    }

    /// <summary>Verify the genuine original reserve receipt for the Order expiry barrier.
    /// Existing historic compensation states do not turn a rejected receipt into a reservation.</summary>
    public static OrderPromotionReserveReceipt? ReadOriginalReservedReceipt(AcceptedPromotionIntent intent,
        OrderPromotionAcceptedMaterial material) => OrderPromotionReserveReceiptCodec.DecodeOriginalReservation(intent, material);

    /// <summary>Validates a final reserve result against the exact accepted intent.
    /// The owning persistence port must refuse malformed or nonfinal receipts.</summary>
    public static OrderPromotionReserveReceipt? ReadFinalReserveReceipt(AcceptedPromotionIntent intent,
        OrderPromotionAcceptedMaterial material) => OrderPromotionReserveReceiptCodec.Decode(intent, material);

    public static OrderPromotionAcceptedMaterial? Decode(AcceptedPromotionIntent? intent)
    {
        if (intent is null || intent.AcceptedSelectionsJson is not { Length: > 0 and <= 32768 }
            || !Fingerprint(intent.AcceptedPlanFingerprint) || intent.CustomerId == Guid.Empty
            || intent.ActorUserId == Guid.Empty || intent.IntentId == Guid.Empty || intent.OperationId == Guid.Empty
            || intent.ClaimId == Guid.Empty || intent.CheckoutId == Guid.Empty || intent.CartId == Guid.Empty
            || intent.CartVersion <= 0 || intent.IntentSchemaVersion <= 0 || intent.PolicyVersion <= 0
            || !Utc(intent.AcceptedAt)) return null;
        try
        {
            var material = JsonSerializer.Deserialize<OrderPromotionAcceptedMaterial>(intent.AcceptedSelectionsJson, Json);
            if (!Valid(material) || material!.Scope.StoreId != intent.StoreId
                || ScopeIdentity(material.Scope) != intent.CommerceScope
                || intent.AcceptedAt < material.ValidFrom || intent.AcceptedAt >= material.ValidUntil) return null;
            // No mutable caller list can survive the owner boundary.
            return material with { Selections = material.Selections with
                { Gifts = Array.AsReadOnly(material.Selections.Gifts.ToArray()) } };
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static bool Valid(OrderPromotionAcceptedMaterial? value)
    {
        if (value is null || value.Version is not (Version or CouponVersion) || !ValidScope(value.Scope)
            || !Fingerprint(value.PolicyFingerprint) || !Fingerprint(value.PlanId) || value.Generation <= 0
            || value.Currency is not { Length: 3 } || !value.Currency.All(c => c is >= 'A' and <= 'Z')
            || value.CurrencyScale is < 0 or > 4 || !Utc(value.ValidFrom) || !Utc(value.ValidUntil)
            || value.ValidUntil <= value.ValidFrom || !Text(value.AcceptanceReference, 256)
            || value.Selections is not { Gifts: not null } s || s.ShippingSelectionRevision is <= 0
            || s.Gifts.Count > 128 || s.ProtectedCouponReference == Guid.Empty
            || (value.Version == CouponVersion) != s.ProtectedCouponReference.HasValue) return false;
        if (s.Payment is { } payment && (payment.MethodId == Guid.Empty || payment.Currency is not { Length: 3 }
            || !payment.Currency.All(c => c is >= 'A' and <= 'Z') || payment.Currency != value.Currency)) return false;
        var keys = new HashSet<(Guid, Guid)>();
        foreach (var gift in s.Gifts)
            if (gift is null || gift.CampaignId == Guid.Empty || gift.RevisionId == Guid.Empty || gift.BenefitId == Guid.Empty
                || gift.RowId == Guid.Empty || gift.EffectiveCommitmentId == Guid.Empty || !Fingerprint(gift.TermsFingerprint)
                || gift.CompositionFingerprint is not null && !Fingerprint(gift.CompositionFingerprint)
                || !keys.Add((gift.RevisionId, gift.BenefitId))) return false;
        return true;
    }

    private static bool ValidScope(OrderPromotionIntentScope? s) =>
        s is not null && Text(s.DeploymentId, 128) && Text(s.Market, 16) && s.StoreId != Guid.Empty
        && (s.Edition == "Marketplace" && s.TenantId is null
            || s.Edition == "SingleStore" && Text(s.TenantId, 128));

    private static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max
        && string.Equals(value, value.Trim(), StringComparison.Ordinal);
    private static bool Fingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= 'a' and <= 'f' or >= '0' and <= '9');
    private static bool Utc(DateTimeOffset value) => value.Offset == TimeSpan.Zero && value.UtcTicks % 10 == 0;
}
