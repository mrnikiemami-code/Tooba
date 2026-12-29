using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Order owns acceptance and reserve outcome before the separate inventory/order/cart transaction.
/// Never calls Promotion with an ambient transaction or falls back to legacy after an unknown attempt.</summary>
public sealed class OrderPromotionReserveCoordinator(IEnumerable<IAcceptedPromotionIntentStore> intentStores,
    IEnumerable<IOrderPromotionReserveIntentReader> owners, IEnumerable<IOrderPromotionReserveGateway> gateways,
    ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce, IClock clock,
    ILogger<OrderPromotionReserveCoordinator> logger)
{
    private static OrderPromotionReserveResult Unavailable() => new(OrderPromotionReserveOutcome.Unavailable);
    private static OrderPromotionReserveResult Unknown() => new(OrderPromotionReserveOutcome.UnknownOutcome);

    private static T? Single<T>(IEnumerable<T> providers) where T : class
    {
        var found = providers.Take(2).ToArray();
        return found.Length == 1 ? found[0] : null;
    }

    // The owner-facing gateway re-evaluates the real accepted plan before the first insert.
    // Same exact operation is recovered before time-sensitive evaluation, even if the offer expired.
    public async Task<OrderPromotionReserveResult> AcceptAsync(AcceptOrderPromotionIntent input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var actor = user.UserId;
        var context = commerce.Current;
        if (!Current(actor, context) || input is null || input.Key is null || input.Material is null
            || input.Key.IntentId == Guid.Empty || input.Key.OperationId == Guid.Empty || input.Key.ClaimId == Guid.Empty
            || input.Key.CheckoutId == Guid.Empty || input.Key.CartId == Guid.Empty
            || input.CartVersion <= 0 || input.IntentSchemaVersion <= 0 || input.PolicyVersion <= 0
            || AcceptedPromotionIntentMaterialCodec.Freeze(input.Material) is not { } frozen
            || AcceptedPromotionIntentMaterialCodec.Encode(frozen) is not string serialized
            || input.AcceptedPlanFingerprint is not { Length: 64 }
            || !input.AcceptedPlanFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
            || !ScopeMatches(frozen.Scope, context!)) return Unavailable();
        input = input with { Material = frozen };
        var intents = Single(intentStores);
        if (intents is null) return Unavailable();
        var existing = await intents.ReadOwnedAsync(input.Key, actor!.Value, token);
        if (!Current(actor, context)) return Unavailable();
        if (existing is not null)
            return KeyMatches(existing, input.Key, actor!.Value) && MatchAccepted(existing, input, serialized)
                ? ReadOutcome(existing) : Unavailable();

        var gateway = Single(gateways);
        if (gateway is null || Single(owners) is null) return Unavailable();
        var verified = await gateway.VerifyAcceptedAsync(input, token);
        if (!Current(actor, context) || verified is null || verified.Key != input.Key
            || verified.ActorUserId != actor || verified.CustomerId == Guid.Empty
            || verified.PlanFingerprint != input.AcceptedPlanFingerprint || verified.PolicyVersion != input.PolicyVersion
            || verified.CartVersion != input.CartVersion || verified.IntentSchemaVersion != input.IntentSchemaVersion
            || AcceptedPromotionIntentMaterialCodec.Encode(verified.Material) != serialized) return Unavailable();
        var now = UtcNow();
        if (now < verified.Material.ValidFrom || now >= verified.Material.ValidUntil) return Unavailable();
        var key = verified.Key;
        var record = AcceptedPromotionIntent.Create(key.IntentId, key.OperationId, key.ClaimId, key.CheckoutId,
            key.CartId, verified.CartVersion, verified.IntentSchemaVersion, verified.CustomerId, verified.ActorUserId,
            verified.Material.Scope.StoreId, AcceptedPromotionIntentMaterialCodec.ScopeIdentity(verified.Material.Scope)!,
            verified.PlanFingerprint, verified.PolicyVersion, serialized, now);
        if (!Current(actor, context)) return Unavailable();
        try
        {
            // A race may have committed the same record. The exact primary read is the only success proof.
            await intents.TryInsertAcceptedAsync(record, token);
            var durable = await intents.ReadOwnedAsync(key, actor.Value, token);
            return Current(actor, context) && durable is not null && durable.CustomerId == verified.CustomerId
                && KeyMatches(durable, key, actor.Value) && MatchAccepted(durable, input, serialized)
                ? ReadOutcome(durable) : Unavailable();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Order promotion acceptance outcome unresolved: {FailureType}", ex.GetType().Name);
            return Unknown(); // no new identity on retry; same operation read
        }
    }

    public async Task<OrderPromotionReserveResult> ReserveAcceptedAsync(OrderPromotionReserveLookup key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var actor = user.UserId;
        var context = commerce.Current;
        if (!Current(actor, context) || key is null || Single(intentStores) is not { } intents) return Unavailable();
        var record = await intents.ReadOwnedAsync(key, actor!.Value, token);
        if (!Current(actor, context) || record is null || !KeyMatches(record, key, actor!.Value)
            || AcceptedPromotionIntentMaterialCodec.Decode(record) is not { } material
            || !ScopeMatches(material.Scope, context!)) return Unavailable();
        if (record.Status != "Accepted" && record.Status != "ReservePending") return ReadOutcome(record);
        var owner = Single(owners);
        var gateway = Single(gateways);
        if (owner is null || gateway is null)
            return record.Status == "ReservePending" ? Unknown() : Unavailable();
        var original = record;
        // Persist the exact operation BEFORE the independent Promotion call. No transaction
        // across modules, including the read/recovery path.
        if (record.Status == "Accepted")
        {
            var utc = UtcNow();
            if (utc < material.ValidFrom || utc >= material.ValidUntil) return Unavailable();
            var before = record.UpdatedAt;
            record.MarkReservePending(utc);
            try
            {
                await intents.TryTransitionAsync(record, "Accepted", before, token);
                record = await intents.ReadOwnedAsync(key, actor.Value, token);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Order promotion pending transition unresolved: {FailureType}", ex.GetType().Name);
                return Unknown();
            }
            if (!Current(actor, context) || record is null || !SameImmutable(original, record)) return Unknown();
            if (record.Status != "ReservePending") return ReadOutcome(record);
        }

        // Now the durable pending intent can be read by Promotion's independent authorizer.
        // Replaying the same key is safe; an expired pending intent may only read the primary receipt.
        OrderPromotionReserveAuthority? authority;
        try { authority = await owner.ReadAsync(key, token); }
        catch (Exception ex)
        {
            // Pending is already durable. A failed owner read is not permission to
            // dispatch or a terminal result; retry must retain this same operation.
            logger.LogWarning("Order promotion reserve authority unresolved: {FailureType}", ex.GetType().Name);
            return Unknown();
        }
        if (!Current(actor, context) || authority is null || authority.ActorUserId != actor
            || authority.CustomerId != record.CustomerId || authority.OperationId != record.OperationId
            || authority.IntentId != record.IntentId || authority.ClaimId != record.ClaimId
            || authority.CheckoutId != record.CheckoutId || authority.CartId != record.CartId
            || authority.CartVersion != record.CartVersion || authority.IntentSchemaVersion != record.IntentSchemaVersion
            || authority.AcceptedPlanFingerprint != record.AcceptedPlanFingerprint || authority.PolicyVersion != record.PolicyVersion
            || AcceptedPromotionIntentMaterialCodec.Encode(authority.Material) != AcceptedPromotionIntentMaterialCodec.Encode(material))
            return Unknown();
        OrderPromotionReserveResult actual;
        // Dispatch the already-decoded immutable primary material, never the owner's mutable collection.
        try { actual = await gateway.ReserveAsync(authority with { Material = material }, token); }
        catch (Exception ex)
        {
            logger.LogWarning("Promotion reserve outcome unresolved: {FailureType}", ex.GetType().Name);
            return Unknown();
        }
        if (!Current(actor, context) || actual is null) return Unknown();
        bool rejected = actual.Outcome == OrderPromotionReserveOutcome.Rejected;
        if (actual.Outcome is not (OrderPromotionReserveOutcome.Reserved or OrderPromotionReserveOutcome.Rejected)
            || !OrderPromotionReserveReceiptCodec.Matches(record, material, actual.Receipt, rejected))
            return Unknown(); // leave pending; never treat absence, timeout or transport error as definitive rejection

        var expectedTime = record.UpdatedAt;
        var receipt = OrderPromotionReserveReceiptCodec.Encode(actual.Receipt!);
        var updated = UtcNow();
        if (updated < expectedTime) return Unknown();
        if (rejected) record.RecordRejectedReceipt(receipt, actual.Receipt!.RejectionCode!, updated);
        else record.RecordReservedReceipt(receipt, updated);
        try
        {
            // Cancellation or failed Order commit after a known Promotion outcome is unresolved
            // until the same operation's receipt is durably recovered; not a new reserve.
            await intents.TryTransitionAsync(record, "ReservePending", expectedTime, CancellationToken.None);
            var durable = await intents.ReadOwnedAsync(key, actor.Value, CancellationToken.None);
            if (!Current(actor, context) || durable is null || !SameImmutable(original, durable)) return Unknown();
            var resolved = ReadOutcome(durable);
            return resolved.Receipt == actual.Receipt && resolved.Outcome == actual.Outcome ? resolved : Unknown();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Order promotion receipt persistence unresolved: {FailureType}", ex.GetType().Name);
            return Unknown();
        }
    }

    // Called only after the independently owned Order transaction fails after a proven hold.
    // The release itself is S14-09; record the exact durable recovery obligation now.
    public async Task<OrderPromotionReserveResult> MarkKnownOrderFailureAsync(OrderPromotionReserveLookup key,
        string failureCode, CancellationToken token)
    {
        var actor = user.UserId; var context = commerce.Current;
        token.ThrowIfCancellationRequested();
        if (!Current(actor, context) || key is null || string.IsNullOrWhiteSpace(failureCode) || failureCode.Length > 128
            || Single(intentStores) is not { } intents)
            return Unavailable();
        var record = await intents.ReadOwnedAsync(key, actor!.Value, token);
        if (!Current(actor, context) || record is null || !KeyMatches(record, key, actor!.Value)
            || AcceptedPromotionIntentMaterialCodec.Decode(record) is not { } material
            || !ScopeMatches(material.Scope, context!)) return Unknown();
        if (record.Status == "CompensationPending") return new(OrderPromotionReserveOutcome.CompensationPending);
        if (ReadOutcome(record).Outcome != OrderPromotionReserveOutcome.Reserved) return Unknown();
        var before = record.UpdatedAt;
        var now = UtcNow();
        if (now < before) return Unknown();
        record.MarkCompensationPending(failureCode, now);
        try
        {
            await intents.TryTransitionAsync(record, "Reserved", before, CancellationToken.None);
            var durable = await intents.ReadOwnedAsync(key, actor.Value, CancellationToken.None);
            return Current(actor, context) && durable is { Status: "CompensationPending" }
                && SameImmutable(record, durable) && durable.PromotionReserveReceiptJson == record.PromotionReserveReceiptJson
                ? new(OrderPromotionReserveOutcome.CompensationPending) : Unknown();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Order promotion compensation obligation unresolved: {FailureType}", ex.GetType().Name);
            return Unknown();
        }
    }

    private bool Current(Guid? actor, CommerceContext? context) =>
        System.Transactions.Transaction.Current is null && context is not null && ReferenceEquals(context, commerce.Current)
        && actor is Guid id && id != Guid.Empty && user.IsAuthenticated && user.UserId == actor;

    private static bool ScopeMatches(OrderPromotionIntentScope scope, CommerceContext context) =>
        scope.DeploymentId == context.Edition.DeploymentId && scope.Edition == context.Edition.Edition.ToString()
        && scope.TenantId == context.Tenant?.TenantId.Value && (context.Edition.Edition switch
        {
            ToobaEdition.Marketplace => context.Tenant is null,
            ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } t
                && t.ConnectionReference == context.DatabaseConnectionReference,
            _ => false
        });

    private DateTimeOffset UtcNow()
    {
        var now = clock.UtcNow.ToUniversalTime();
        return new(now.UtcTicks - now.UtcTicks % 10, TimeSpan.Zero);
    }

    private static bool KeyMatches(AcceptedPromotionIntent record, OrderPromotionReserveLookup key, Guid actor) =>
        record.OperationId == key.OperationId && record.IntentId == key.IntentId && record.ClaimId == key.ClaimId
        && record.CheckoutId == key.CheckoutId && record.CartId == key.CartId && record.ActorUserId == actor;

    private static bool SameImmutable(AcceptedPromotionIntent before, AcceptedPromotionIntent after) =>
        KeyMatches(after, new(before.OperationId, before.IntentId, before.ClaimId, before.CheckoutId, before.CartId), before.ActorUserId)
        && after.CartVersion == before.CartVersion && after.IntentSchemaVersion == before.IntentSchemaVersion
        && after.CustomerId == before.CustomerId && after.StoreId == before.StoreId && after.CommerceScope == before.CommerceScope
        && after.AcceptedPlanFingerprint == before.AcceptedPlanFingerprint && after.PolicyVersion == before.PolicyVersion
        && after.AcceptedAt == before.AcceptedAt
        && AcceptedPromotionIntentMaterialCodec.Decode(before) is { } oldMaterial
        && AcceptedPromotionIntentMaterialCodec.Decode(after) is { } newMaterial
        && AcceptedPromotionIntentMaterialCodec.Encode(oldMaterial) is string previous
        && previous == AcceptedPromotionIntentMaterialCodec.Encode(newMaterial);

    private static bool MatchAccepted(AcceptedPromotionIntent record, AcceptOrderPromotionIntent input, string serialized) =>
        record.CartVersion == input.CartVersion && record.IntentSchemaVersion == input.IntentSchemaVersion
        && record.AcceptedPlanFingerprint == input.AcceptedPlanFingerprint && record.PolicyVersion == input.PolicyVersion
        && AcceptedPromotionIntentMaterialCodec.Decode(record) is { } material
        && AcceptedPromotionIntentMaterialCodec.Encode(material) == serialized;

    private static OrderPromotionReserveResult ReadOutcome(AcceptedPromotionIntent record)
    {
        var material = AcceptedPromotionIntentMaterialCodec.Decode(record);
        if (material is null) return Unavailable();
        return record.Status switch
        {
            "Accepted" => new(OrderPromotionReserveOutcome.Accepted),
            "Reserved" when OrderPromotionReserveReceiptCodec.Decode(record, material) is { } receipt =>
                new(OrderPromotionReserveOutcome.Reserved, receipt),
            "Rejected" when OrderPromotionReserveReceiptCodec.Decode(record, material) is { } rejected =>
                new(OrderPromotionReserveOutcome.Rejected, rejected),
            "CompensationPending" => new(OrderPromotionReserveOutcome.CompensationPending),
            "Released" => Unavailable(),
            _ => Unknown()
        };
    }
}
