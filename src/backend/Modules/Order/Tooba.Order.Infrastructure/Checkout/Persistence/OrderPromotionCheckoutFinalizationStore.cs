using Tooba.Tax.Contracts.Ports;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.ReservationCycle.Contracts;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Domain.Enums;
using Tooba.Order.Infrastructure.Checkout.Abuse;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Independent original co-committed checkout, H2, Cart conversion and process receipt.
/// Not a paid/confirmed/Promotion-consumed result, future stock guarantee or Payment permission.</summary>
internal sealed record OrderPromotionCheckoutCommittedReceipt(Guid CheckoutId, Guid OperationId, Guid ProcessId,
    OrderHistoricalFinancialSnapshot History, PromotionCheckoutCartReceipt Cart);

/// <summary>Actual S16 owner finalization candidate; deliberately unregistered. Explicit NEW
/// materialization only after independently acquired H0, current original H1/S14 and original
/// durable stock request+receipt; actual complete physical/Tax/Shipping/cycle owner facts required.
/// This method NEVER reserves new stock, reprices, dispatches Promotion, initiates payment or
/// releases/compensates on failure. Recovery-only uses ReadCommittedAsync exclusively.</summary>
internal sealed class OrderPromotionCheckoutFinalizationStore(CheckoutDirectory directory,
    IPromotionCheckoutCartTransactionPort cartOwner, IPromotionCheckoutStockOwnerPort stockOwner,
    OrderPromotionStockPreparationStore preparations, ICurrentCommerceContext commerce, IDatabaseConnectionResolver database,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user)
{
    private OrderDbContext Db => directory._db;
    private OrderHistoricalFinancialSnapshotStore HistoryStore => new(Db, commerce, user, database, stores);

    internal async Task<OrderPromotionCheckoutCommittedReceipt?> CommitNewAsync(
        OriginalOrderPromotionCheckoutCapture original, OrderPromotionReserveAuthority? authority,
        OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        OrderPromotionCheckoutOwnerFacts owners, TaxCheckoutEvidence taxEvidence,
        int maximumCartLines, int maximumPreparationBytes, int maximumHistoryBytes, int rowBudget, CancellationToken token)
    {
        var cartRequest = CartRequest(original, maximumCartLines);
        if (cartRequest is null || !Owns(original, independent: true) || maximumHistoryBytes <= 0
            || rowBudget is <= 0 or int.MaxValue || maximumPreparationBytes <= 0
            || directory._cycles is null || directory._cyclePolicy is null
            || directory._abuseGate is not CheckoutAbuseGate)
            return null;

        // A replay of an already committed operation needs no current quote, TTL, stock or Tax
        // recomputation. The read never creates. Missing readback alone is not proof of absence.
        var recovered = await ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes, rowBudget, token);
        if (recovered is not null)
            return recovered;
        // Independently read the immutable pre-effect original; never accept a reconstructed
        // vector or reset its hold deadline after a lost Inventory/Order response.
        var prepared = await preparations.ReadAsync(original, maximumPreparationBytes, rowBudget, token);
        if (prepared.Status != OrderPromotionStockPreparationStatus.Original || prepared.Preparation is not { } plan
            || !StockIdentity(original, plan.Stock, h1) || !MatchesPreparedOwners(plan, owners))
            return null;
        var originalStockRequest = plan.Stock;
        var originalCyclePolicy = plan.CyclePolicy;
        await directory._guard.EnsureCanMutateAsync(token);
        var abuse = await directory._abuseGate.LoadSettingsAsync(token);
        var binding = original.Envelope.Binding;
        var key = binding.Key;
        var processId = ProcessId(key.OperationId);
        var submissionKey = SubmissionKey(key.OperationId);
        try
        {
            await using var tx = await Db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            bool Current() => Owns(original, independent: false)
                && ReferenceEquals(Db.Database.CurrentTransaction, tx);
            if (!Current())
                return null;
            await Db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
            await Db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
            var cartLock = $"order.promotion-checkout.cart:{key.CartId:N}";
            await Db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT pg_advisory_xact_lock(hashtextextended({cartLock}, 0))
                """, token);
            // Lock the actual original H0. The exact existing S14 intent (if positive)
            // is then locked before Cart and Inventory owner rows. Existing expiry/cancel
            // triggers remain the final database veto; no second Promotion lifecycle ledger.
            var captured = await Db.Database.SqlQuery<Guid>($"""
                SELECT operation_id AS "Value" FROM "order".promotion_checkout_captures
                WHERE operation_id={key.OperationId} AND intent_id={key.IntentId}
                    AND claim_id={key.ClaimId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                    AND actor_user_id={binding.ActorUserId} AND store_id={binding.Scope.StoreId}
                    AND cart_version={binding.CartVersion} AND payload_fingerprint={original.Fingerprint}
                    AND schema_version={original.Envelope.SchemaVersion} AND NOT pg_is_in_recovery()
                FOR UPDATE
                """).ToArrayAsync(token);
            if (captured.Length != 1 || captured[0] != key.OperationId || !Current())
                return null;
            var now = await DatabaseNowAsync(token);
            if (now == default || now >= originalStockRequest.ExpiresAt
                || OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget) is null)
                return null;
            if (!await ProveCreationStateAsync(original, authority, reserve, now, token))
                return null;
            // Prove absence of all actual local effects under the original creation locks.
            // Existing checkout or surviving process/H2 without verified readback -> UNKNOWN.
            if (await Db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId
                    || x.CartId == key.CartId || x.IdempotencyKey == submissionKey, token)
                || await Db.HistoricalFinancialSnapshots.AsNoTracking().AnyAsync(x => x.OperationId == key.OperationId
                    || x.CheckoutId == key.CheckoutId || x.CartId == key.CartId, token)
                || await Db.CheckoutProcesses.AsNoTracking().AnyAsync(x => x.ProcessId == processId
                    || x.SubmissionIdempotencyKey == submissionKey, token))
                return null;
            await directory._abuseGate.EnsureCanStartInitialReservationAsync(binding.ActorUserId, abuse, token);
            await using var cartFence = await cartOwner.AcquireAsync(cartRequest, tx.GetDbTransaction(), maximumCartLines, token);
            if (cartFence is null || !ExactReuse(originalStockRequest, cartFence.OriginalCartHolds) || !Current())
                return null;
            // No new stock reservation here. The real owner locks ALL actual original holds
            // in this same physical transaction. A missing/expired/unknown receipt aborts.
            var stock = await stockOwner.LockForOrderAsync(originalStockRequest, tx.GetDbTransaction(), rowBudget, token);
            now = await DatabaseNowAsync(token);
            if (stock.Outcome != PromotionCheckoutStockOutcome.Live || stock.Receipt is not { } stockReceipt
                || now == default || !Current())
                return null;
            var taxRequest = OrderPromotionCheckoutTaxEvidenceProducer.BuildRequest(original, authority, reserve, h1, now, rowBudget);
            if (taxRequest is null || !OrderPromotionCheckoutTaxEvidenceProducer.MatchesRequest(original, taxRequest, taxEvidence)
                || taxEvidence.Policy.ValidUntil <= now)
                return null;
            var history = OrderPromotionCheckoutHistoryProducer.Build(original, authority, reserve, h1, owners, taxEvidence, now, rowBudget);
            if (history is null) return null;
            var candidate = OrderPromotionCheckoutAggregateFactory.CreateWithStockReceipt(original, authority, reserve, h1,
                history, owners, originalStockRequest, stock, now, rowBudget);
            if (candidate is null)
                return null;
            var group = candidate.Checkout;
            // Preserve the existing actual owner abuse + reservation-cycle behavior. Never choose
            // a default TTL; original prepared owner policy must still match the actual policy.
            var actualPolicy = await directory._cyclePolicy.ResolveAsync(group.SellerOrders.SelectMany(x => x.Lines)
                .Select(x => new ReservationCyclePolicyLine(x.OfferId, x.CategoryIdSnapshot)).ToArray(), token);
            if (actualPolicy != originalCyclePolicy || actualPolicy.InitialHoldMinutes <= 0
                || originalStockRequest.ExpiresAt > stockReceipt.RecordedAt.AddMinutes(actualPolicy.InitialHoldMinutes))
                return null;
            now = await DatabaseNowAsync(token);
            if (now == default || !Deadlines(original, reserve, originalStockRequest, now) || !Current())
                return null;
            var process = CheckoutProcess.Start(processId, submissionKey, key.CartId,
                $"promotion-v2-process:{key.OperationId:N}", now);
            process.MarkValidating(now);
            process.MarkInventoryReserving(now);
            await directory._commitBarrier.OnAfterReserveAsync(token);
            process.MarkOrderPersisting(key.CheckoutId, now);
            Db.CheckoutProcesses.Add(process);
            Db.Checkouts.Add(group);
            directory._cycles.PrepareStart(group.CheckoutId, ReservationCycleReason.InitialPayment,
                now, originalStockRequest.ExpiresAt, actualPolicy,
                stockReceipt.Holds.Select(x => x.ReservationId).ToArray(), "order-commit",
                $"cycle:{group.CheckoutId:N}:1", null);
            directory._abuseGate.PrepareInitialCommit(binding.ActorUserId, group.CheckoutId,
                group.SellerOrders.Select(x => x.SellerOrderId).Order().First(), abuse, now);
            if (!await HistoryStore.StageOriginalAsync(original, candidate, taxEvidence, maximumHistoryBytes, rowBudget, token))
                return null;
            process.MarkCartCommitting(now);
            var stagedCart = await cartFence.StageConversionAsync(token);
            if (stagedCart is null || stagedCart.OperationId != key.OperationId || stagedCart.CheckoutId != key.CheckoutId
                || stagedCart.CartId != key.CartId || stagedCart.OriginalCaptureFingerprint != original.Fingerprint)
                return null;
            await directory._commitBarrier.OnAfterCartConvertedWriteAsync(token);
            process.MarkPaymentPending(now);
            // One Order SaveChanges: actual root/sellers/lines/groups, original H2, cycle,
            // abuse commit, and stable process. Existing S14 insertion trigger stamps
            // promotion_checkout_created_at in this transaction, or aborts it.
            await Db.SaveChangesAsync(token);
            await directory._commitBarrier.OnAfterOrderWriteAsync(token);
            now = await DatabaseNowAsync(token);
            if (!Current() || now == default || taxEvidence.Policy.ValidUntil <= now || !Deadlines(original, reserve, originalStockRequest, now)
                || !await ProveCreatedStateAsync(original, token))
                return null;
            // Cart and Inventory owner wrappers never own this transaction. Reservation row locks
            // remain held until the physical commit; DB-clock deadline is checked immediately before it.
            await cartFence.DisposeAsync();
            await tx.CommitAsync(token);
        }
        finally
        {
            // No retries with a new key and NO release on a lost/failed commit response.
            Db.ChangeTracker.Clear();
        }

        return await ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes, rowBudget, token);
    }

    internal async Task<OrderPromotionCheckoutCommittedReceipt?> ReadCommittedAsync(
        OriginalOrderPromotionCheckoutCapture original, int maximumCartLines, int maximumHistoryBytes,
        int rowBudget, CancellationToken token)
    {
        var request = CartRequest(original, maximumCartLines);
        if (request is null || !Owns(original, independent: true))
            return null;
        var history = await HistoryStore.ReadOwnedOriginalAsync(original, maximumHistoryBytes, rowBudget, token);
        if (history is null || !Owns(original, independent: true))
            return null;
        var key = original.Envelope.Binding.Key;
        var processId = ProcessId(key.OperationId);
        var submission = SubmissionKey(key.OperationId);
        var process = await Db.CheckoutProcesses.AsNoTracking().SingleOrDefaultAsync(x => x.ProcessId == processId
            && x.CheckoutId == key.CheckoutId && x.CartId == key.CartId && x.SubmissionIdempotencyKey == submission, token);
        if (process?.IsSubmitSucceeded != true || !await ProveCreatedStateAsync(original, token))
            return null;
        var cart = await cartOwner.ReadCommittedAsync(request, maximumCartLines, token);
        return cart is not null && Owns(original, independent: true)
            ? new(key.CheckoutId, key.OperationId, processId, history, cart) : null;
    }

    private static bool MatchesPreparedOwners(OrderPromotionStockPreparation preparation, OrderPromotionCheckoutOwnerFacts owners)
    {
        if (owners is null || owners.Lines.Count != preparation.Lines.Count) return false;
        try
        {
            var refs = preparation.Lines.ToDictionary(x => x.OrderLineId);
            foreach (var owner in owners.Lines)
            {
                if (!refs.Remove(owner.OrderLineId, out var source) || owner.VariantId != source.ReferenceVariantId
                    || owner.CategoryId != source.CategoryId || owner.UnitCode != source.QuantityPolicy.UnitCode
                    || owner.UnitDisplay != source.QuantityPolicy.UnitDisplayName
                    || owner.Quantity.UnitOfMeasureId != source.QuantityPolicy.UnitOfMeasureId
                    || owner.Quantity.Scale != source.QuantityPolicy.DecimalPlaces
                    || (owner.Quantity.StepScaled is long step
                        ? OrderAcceptedV2Amounts.Quantity(step, owner.Quantity.Scale) : (decimal?)null) != source.QuantityPolicy.Step)
                    return false;
            }
            return refs.Count == 0;
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or ContractOperationException) { return false; }
    }

    private bool Owns(OriginalOrderPromotionCheckoutCapture original, bool independent) =>
        original?.Envelope.Binding is { } b && user.IsAuthenticated && user.UserId == b.ActorUserId
        && System.Transactions.Transaction.Current is null && Db.Database.IsNpgsql()
        && (!independent || Db.Database.CurrentTransaction is null && !Db.ChangeTracker.Entries().Any())
        && OrderPromotionIntentScopeAuthority.Matches(b.Scope, commerce.Current, stores.Current)
        && string.Equals(Db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

    private Task<DateTimeOffset> DatabaseNowAsync(CancellationToken token) =>
        Db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);

    private async Task<bool> ProveCreationStateAsync(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, DateTimeOffset now, CancellationToken token)
    {
        var b = original.Envelope.Binding;
        var key = b.Key;
        if (b.IsNoEligible)
            return authority is null && reserve is null && !await Db.AcceptedPromotionIntents.AsNoTracking().AnyAsync(x =>
                x.CartId == key.CartId || x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId
                || x.IntentId == key.IntentId || x.ClaimId == key.ClaimId, token);
        if (authority is null || reserve is null)
            return false;
        var row = await Db.AcceptedPromotionIntents.FromSqlInterpolated($"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE operation_id={key.OperationId} AND intent_id={key.IntentId} AND claim_id={key.ClaimId}
                AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND actor_user_id={b.ActorUserId} AND store_id={b.Scope.StoreId} AND NOT pg_is_in_recovery()
            FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(token);
        return row is not null && row.Status == "Reserved" && row.PromotionLifecycleFencedAt is not null
            && row.PromotionCheckoutCreatedAt is null && row.PromotionExpiryBarrierAt is null
            && row.PromotionCancelledAt is null && row.PromotionPostCheckoutOperationId is null
            && row.CartVersion == b.CartVersion && row.CustomerId == authority.CustomerId
            && row.IntentSchemaVersion == authority.IntentSchemaVersion && row.PolicyVersion == authority.PolicyVersion
            && row.AcceptedPlanFingerprint == authority.AcceptedPlanFingerprint
            && AcceptedPromotionIntentMaterialCodec.Decode(row) is { } material
            && material.Scope == b.Scope && material.ValidFrom <= now && now < material.ValidUntil
            && AcceptedPromotionIntentMaterialCodec.Encode(material) == AcceptedPromotionIntentMaterialCodec.Encode(authority.Material)
            && AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material) == reserve;
    }

    private async Task<bool> ProveCreatedStateAsync(OriginalOrderPromotionCheckoutCapture original, CancellationToken token)
    {
        var b = original.Envelope.Binding;
        var key = b.Key;
        if (await DatabaseNowAsync(token) == default
            || !await Db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId
                && x.CartId == key.CartId && x.PlacedByUserId == b.ActorUserId
                && x.IdempotencyKey == SubmissionKey(key.OperationId), token))
            return false;
        return b.IsNoEligible
            ? !await Db.AcceptedPromotionIntents.AsNoTracking().AnyAsync(x => x.CartId == key.CartId
                || x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId, token)
            : await Db.AcceptedPromotionIntents.AsNoTracking().AnyAsync(x => x.OperationId == key.OperationId
                && x.IntentId == key.IntentId && x.ClaimId == key.ClaimId && x.CheckoutId == key.CheckoutId
                && x.CartId == key.CartId && x.ActorUserId == b.ActorUserId && x.StoreId == b.Scope.StoreId
                && x.PromotionLifecycleFencedAt != null && x.PromotionCheckoutCreatedAt != null
                && x.PromotionExpiryBarrierAt == null, token);
    }

    private static bool StockIdentity(OriginalOrderPromotionCheckoutCapture original,
        PromotionCheckoutStockRequest request, PromotionClaimAllocationsSnapshot? h1)
    {
        var b = original.Envelope.Binding;
        return request is not null && request.OperationId == b.Key.OperationId && request.CheckoutId == b.Key.CheckoutId
            && request.CartId == b.Key.CartId && request.CartVersion == b.CartVersion && request.ActorUserId == b.ActorUserId
            && request.OriginalCaptureFingerprint == original.Fingerprint && request.ClaimAllocationFingerprint == h1?.SnapshotFingerprint
            && request.ScopeFingerprint == (h1?.ScopeFingerprint ?? AcceptedPromotionIntentMaterialCodec.ScopeIdentity(b.Scope));
    }

    private static bool ExactReuse(PromotionCheckoutStockRequest request, IReadOnlyDictionary<Guid, Guid> original)
    {
        var reused = request.Lines.SelectMany(line => line.Components.Where(c => c.ExistingReservationId.HasValue)
            .Select(c => (line.CartLineId, c.ExistingReservationId))).ToArray();
        return reused.Length == original.Count && reused.All(x => x.CartLineId is { } cartLineId
            && original.TryGetValue(cartLineId, out var id) && id == x.ExistingReservationId)
            && reused.Select(x => x.CartLineId).Distinct().Count() == reused.Length;
    }

    private static bool Deadlines(OriginalOrderPromotionCheckoutCapture original, OrderPromotionReserveReceipt? reserve,
        PromotionCheckoutStockRequest stock, DateTimeOffset now) => now < original.Envelope.Binding.QuoteValidUntil
        && original.Envelope.Capture.CartExpiresAt is { } cartExpiry && now < cartExpiry
        && now < stock.ExpiresAt && (reserve?.ExpiresAt is not { } claimExpiry || now < claimExpiry)
        && original.Envelope.Capture.ShippingGroups.All(x => x.Plan.AcceptedEvidence is { } evidence
            && (evidence.CarrierQuote is not { } carrier || now < carrier.FreshUntilUtc));

    internal static PromotionCheckoutCartRequest? CartRequest(OriginalOrderPromotionCheckoutCapture original, int maximumCartLines)
    {
        if (original?.Envelope is not { Binding: not null, Capture: not null } envelope
            || envelope.Capture.CartExpiresAt is not { } expiry || maximumCartLines <= 0
            || envelope.Capture.PaidLines.Count == 0 || envelope.Capture.PaidLines.Count > maximumCartLines)
            return null;
        var b = envelope.Binding;
        var c = envelope.Capture;
        return new(b.Key.OperationId, b.Key.CheckoutId, b.Key.CartId, b.CartVersion, b.ActorUserId,
            b.Scope.StoreId, c.Market, c.Channel.ToString(), b.Currency, expiry, original.Fingerprint,
            c.PaidLines.Select(x => new PromotionCheckoutCartLine(x.CartLineId, x.OfferId, x.CatalogVariantId,
                x.SellerPartyId, x.PriceId, x.MerchandisingCampaignId, x.ExistingReservationId, x.Quantity,
                x.UnitAmount, x.QuotedAt)).ToArray());
    }

    private static string SubmissionKey(Guid operation) => $"promotion-v2:{operation:N}";
    private static Guid ProcessId(Guid operation)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"tooba.order.promotion.checkout-process.v1:{operation:N}"))[..16];
        bytes[7] = (byte)((bytes[7] & 0x0f) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes);
    }
}
