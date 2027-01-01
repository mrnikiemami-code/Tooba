using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Returns;
using Tooba.Returns.Application.ReturnRequests.Commands;
using Tooba.Returns.Application.ReturnRequests.Models;
using Tooba.Returns.Contracts.Errors;
using Tooba.Returns.Domain.Aggregates;
using Tooba.Returns.Domain.ValueObjects;
using Tooba.Returns.Infrastructure.Evaluators;

namespace Tooba.Returns.Infrastructure.Directories;

public sealed partial class ReturnDirectory
{
    private async Task<HistoricalReturnBasis> ReadHistoricalBasisAsync(OrderReturnContextSnapshot order,
        CancellationToken token) => _historicalBasis is null
            ? new(HistoricalReturnBasisStatus.NotConfigured)
            : await _historicalBasis.ReadAsync(order, token);

    private static void RequireLegacy(HistoricalReturnBasis basis)
    {
        // NotConfigured is only the pre-V2 host compatibility state. Rollout must install H2 and fence Order's
        // legacy return bridge before any V2 order can reach this host.
        if (basis.Status is not (HistoricalReturnBasisStatus.Legacy or HistoricalReturnBasisStatus.NotConfigured))
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
    }

    private async Task RequireLegacyMoneyAsync(ReturnRequest request, CancellationToken token)
    {
        if (request.HistoricalAllocationEvidence is not null)
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        // When the real H2 producer is installed, a pre-existing unclassified case must not bypass the V2 fence.
        if (_historicalBasis is null || !_historicalBasis.HasProvider) return;
        var order = await _orders.GetReturnContextAsync(request.SellerOrderId, token)
            ?? throw new ContractOperationException(ReturnsErrorCodes.Missing);
        if (order.CheckoutId != request.CheckoutId || order.SellerPartyId != request.SellerPartyId)
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        RequireLegacy(await ReadHistoricalBasisAsync(order, token));
    }

    private static HistoricalReturnPlan DecodeHistorical(ReturnRequest request)
    {
        try
        {
            var plan = HistoricalReturnPlan.Decode(request.HistoricalAllocationEvidence!);
            if (plan.CheckoutId != request.CheckoutId || plan.SellerOrderId != request.SellerOrderId ||
                plan.Currency != request.Currency || plan.Money(plan.TotalMinor()) != request.RefundAmount)
                throw new ArgumentException("returns.history.binding");
            return plan;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException
            or System.Text.Json.JsonException or NullReferenceException)
        {
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        }
    }

    private static void RequireHistoricalNative(HistoricalReturnPlan? plan, Guid orderLineId, decimal quantity,
        string errorCode)
    {
        if (plan is null || quantity == 0m) return;
        try
        {
            var line = plan.Lines.Single(x => x.OrderLineId == orderLineId);
            if (quantity > line.RequestedQuantity) throw new ArgumentException("returns.history.quantity");
            _ = HistoricalReturnAllocation.ToNative(quantity, line.Scale, line.Step);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { throw new ContractOperationException(errorCode); }
    }

    private static bool HistoricalReplayMatches(ReturnRequest request, HistoricalReturnBasis basis)
    {
        var plan = DecodeHistorical(request);
        return plan.SnapshotFingerprint == basis.History!.SnapshotFingerprint &&
            plan.SellerFingerprint == basis.Seller!.SellerSnapshotFingerprint &&
            plan.PaymentFingerprint == basis.Payment!.PaymentEvidenceFingerprint &&
            plan.PaymentId == basis.Payment.PaymentId && plan.PaymentAttemptId == basis.Payment.AttemptId &&
            plan.CurrencyScale == basis.History.CurrencyScale && plan.Currency == basis.History.Currency;
    }

    // Only Returns-owned facts are read inside the existing seller-order serialization scope.
    private async Task<HistoricalReturnPlan> BuildHistoricalPlanAsync(HistoricalReturnBasis basis,
        HistoricalReturnPolicy policy, OrderReturnContextSnapshot order, CreateReturnCommand command, CancellationToken token)
    {
        var history = basis.History!;
        var seller = basis.Seller!;
        var payment = basis.Payment!;
        if (command.Items.Count is 0 or > 4096)
            throw new ContractOperationException(ReturnsErrorCodes.QuantityExceeded);
        if (command.RefundDestination != RefundDestination.OriginalPayment || !_db.Database.IsRelational())
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);

        var occupying = await ReadHistoricalOccupancyAsync(basis, policy, order.SellerOrderId, token);

        var lines = new List<HistoricalReturnLinePlan>();
        try
        {
            foreach (var item in command.Items.OrderBy(x => x.OrderLineId))
            {
                lines.Add(BuildHistoricalLine(basis, policy, order, item.OrderLineId, item.Quantity, occupying));
            }
            var plan = new HistoricalReturnPlan(history.CheckoutId, seller.SellerOrderId, history.SnapshotFingerprint,
                seller.SellerSnapshotFingerprint, payment.PaymentEvidenceFingerprint, payment.PaymentId, payment.AttemptId,
                history.Currency, history.CurrencyScale, policy.PolicyId, policy.Version, HistoricalReturnPolicyReader.Fingerprint(policy), policy.D03ApprovalReference,
                policy.D06ApprovalReference, policy.ResidualRule, lines, BuildHistoricalShipping(basis, policy, lines, occupying));
            _ = plan.Money(plan.TotalMinor());
            return plan;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        }
    }

    private static IReadOnlyList<HistoricalReturnShippingPlan> BuildHistoricalShipping(HistoricalReturnBasis basis,
        HistoricalReturnPolicy policy, IReadOnlyList<HistoricalReturnLinePlan> lines, IReadOnlyList<HistoricalReturnPlan> occupying)
    {
        if (policy.ShippingTreatment != HistoricalShippingTreatment.FullGroupAllMembers) return [];
        var entire = lines.Where(x => HistoricalReturnAllocation.ToNative(x.RequestedQuantity, x.Scale, x.Step) == x.OriginalQuantity)
            .Select(x => x.OrderLineId).ToHashSet();
        var groups = new List<HistoricalReturnShippingPlan>();
        foreach (var group in basis.Seller!.ShippingGroups.OrderBy(x => x.OrderShippingGroupId))
        {
            if (group.OrderLineIds.Count == 0 || group.OrderLineIds.Distinct().Count() != group.OrderLineIds.Count)
                throw new ArgumentException("returns.history.shipping_members");
            if (!group.OrderLineIds.All(entire.Contains)) continue;
            if (occupying.SelectMany(x => x.ShippingGroups ?? []).Any(x => x.OrderShippingGroupId == group.OrderShippingGroupId))
                throw new ArgumentException("returns.history.shipping_occupied");
            var slices = basis.PaidSeller!.Slices.Where(x => x.OrderShippingGroupId == group.OrderShippingGroupId && x.TaxSliceId is null)
                .OrderBy(x => x.AllocationId).Select(x => new HistoricalReturnPaidSlice(x.AllocationId, x.PaidMinor)).ToArray();
            if (slices.Sum(x => x.PaidMinor) != group.NetMinor)
                throw new ArgumentException("returns.history.shipping_payment");
            var tax = HistoricalReturnTaxBinder.BindGroup(basis, policy, group);
            if (group.NetMinor == 0 && tax is null) continue;
            groups.Add(new(group.OrderShippingGroupId, group.SourceShippingGroupId, group.AcceptedQuoteVersion,
                group.OrderLineIds.Order().ToArray(), slices, tax));
        }
        return groups;
    }

    private async Task<IReadOnlyList<HistoricalReturnPlan>> ReadHistoricalOccupancyAsync(HistoricalReturnBasis basis,
        HistoricalReturnPolicy policy, Guid sellerOrderId, CancellationToken token, Guid? excludeCaseId = null)
    {
        var history = basis.History!;
        var seller = basis.Seller!;
        var payment = basis.Payment!;
        var previous = await _db.ReturnRequests.AsNoTracking().Where(x => x.SellerOrderId == sellerOrderId)
            .Take(4097).ToListAsync(token);
        if (previous.Count > 4096 || previous.Any(x => x.HistoricalAllocationEvidence is null))
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        var releasedIds = previous.Where(x => x.Status is ReturnRequestStatus.Rejected or ReturnRequestStatus.Cancelled)
            .Select(x => x.ReturnRequestId).ToArray();
        var live = await _db.ReturnDeliveryAllocations.AsNoTracking()
            .Where(x => releasedIds.Contains(x.ReturnRequestId) && x.ReleasedAt == null)
            .Select(x => x.ReturnRequestId).Distinct().ToListAsync(token);
        var attempts = await _db.RefundAttempts.AsNoTracking().Where(x => releasedIds.Contains(x.ReturnRequestId))
            .Select(x => x.ReturnRequestId).Distinct().ToListAsync(token);
        // Batch read all physical receipts and actual handbacks; only exact per-item/condition equality releases
        // a rejected case. An orphan, ambiguous, incomplete or contradictory row keeps its interval reserved.
        var receiptRows = await _db.ReturnReceiptLines.AsNoTracking()
            .Where(x => releasedIds.Contains(x.ReturnRequestId))
            .Select(x => new { x.ReturnRequestId, x.ReturnReceiptId, x.ReturnItemId, x.Quantity, x.Condition, x.HistoricalBundleInspection }).Take(16385).ToListAsync(token);
        var custodyRows = await _db.ReturnItemCustodies.AsNoTracking()
            .Where(x => releasedIds.Contains(x.ReturnRequestId))
            .Select(x => new { x.ReturnRequestId, x.ReturnItemId, x.Quantity, x.Condition, x.RecipientUserId, x.ProofReference, x.HistoricalBundleInspection })
            .Take(16385).ToListAsync(token);
        if (receiptRows.Count > 16384 || custodyRows.Count > 16384)
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        var receiptHeaders = await _db.ReturnReceipts.AsNoTracking().Where(x => releasedIds.Contains(x.ReturnRequestId))
            .Select(x => new { x.ReturnRequestId, x.ReturnReceiptId }).Take(16385).ToListAsync(token);
        if (receiptHeaders.Count > 16384) throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        var heldIds = live.Concat(attempts).ToHashSet();
        var headersWithLines = receiptRows.Select(x => (x.ReturnRequestId, x.ReturnReceiptId)).ToHashSet();
        var headers = receiptHeaders.Select(x => (x.ReturnRequestId, x.ReturnReceiptId)).ToHashSet();
        foreach (var header in headers.Where(x => !headersWithLines.Contains(x))) heldIds.Add(header.ReturnRequestId);
        foreach (var row in receiptRows.Where(x => !headers.Contains((x.ReturnRequestId, x.ReturnReceiptId)) ||
            x.Quantity <= 0 || x.Condition is not (ReturnItemCondition.Usable or ReturnItemCondition.Damaged)))
            heldIds.Add(row.ReturnRequestId);
        var owners = previous.ToDictionary(x => x.ReturnRequestId, x => x.RequestedByUserId);
        var receiptsByCase = receiptRows.ToLookup(x => x.ReturnRequestId);
        var custodyByCase = custodyRows.ToLookup(x => x.ReturnRequestId);
        foreach (var id in receiptRows.Select(x => x.ReturnRequestId).Concat(custodyRows.Select(x => x.ReturnRequestId)).Distinct())
        {
            var received = receiptsByCase[id]
                .GroupBy(x => (x.ReturnItemId, Condition: x.Condition.ToString())).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            var returnedRows = custodyByCase[id].ToArray();
            var returned = returnedRows.GroupBy(x => (x.ReturnItemId, x.Condition)).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            if (received.Count != returned.Count || received.Any(x => x.Value <= 0 || returned.GetValueOrDefault(x.Key) != x.Value) ||
                returnedRows.Any(x => x.Quantity <= 0 || x.Condition is not (nameof(ReturnItemCondition.Usable) or nameof(ReturnItemCondition.Damaged)) || x.RecipientUserId != owners[id] || string.IsNullOrWhiteSpace(x.ProofReference)))
                heldIds.Add(id);
        }
        var previousIds = owners.Keys.ToArray();
        var previousItems = await _db.ReturnItems.AsNoTracking().Where(x => previousIds.Contains(x.ReturnRequestId))
            .Take(16385).ToListAsync(token);
        if (previousItems.Count > 16384) throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        var itemsByCase = previousItems.ToLookup(x => x.ReturnRequestId);
        var occupying = new List<HistoricalReturnPlan>();
        foreach (var prior in previous)
        {
            var plan = DecodeHistorical(prior);
            var items = itemsByCase[prior.ReturnRequestId].ToArray();
            if (items.Length != plan.Lines.Count || plan.Lines.Any(line => !items.Any(item => item.OrderLineId == line.OrderLineId &&
                item.Quantity == line.RequestedQuantity && item.ReservationId == line.InventoryReservationId && item.UnitPriceSnapshot == 0m)))
                throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
            var orderLineByItem = items.ToDictionary(x => x.ReturnItemId, x => x.OrderLineId);
            if (receiptsByCase[prior.ReturnRequestId].Any(x => !orderLineByItem.TryGetValue(x.ReturnItemId, out var orderLine) ||
                !VerifyBundleInspection(plan, orderLine, x.Quantity, x.Condition, x.HistoricalBundleInspection)) ||
                custodyByCase[prior.ReturnRequestId].Any(x => !orderLineByItem.TryGetValue(x.ReturnItemId, out var orderLine) ||
                    !Enum.TryParse<ReturnItemCondition>(x.Condition, out var condition) ||
                    !VerifyBundleInspection(plan, orderLine, x.Quantity, condition, x.HistoricalBundleInspection)))
                heldIds.Add(prior.ReturnRequestId);
            if (items.Any(x => x.Disposition != ReturnItemDisposition.None || x.UsableRestockedQuantity is not null ||
                x.DamagedRecordedQuantity is not null)) heldIds.Add(prior.ReturnRequestId);
            // Changing the current policy, payment evidence or snapshot cannot re-slice old allocations.
            if (plan.SnapshotFingerprint != history.SnapshotFingerprint || plan.SellerFingerprint != seller.SellerSnapshotFingerprint ||
                plan.PaymentFingerprint != payment.PaymentEvidenceFingerprint || plan.PaymentId != payment.PaymentId ||
                plan.PaymentAttemptId != payment.AttemptId || plan.Currency != history.Currency || plan.CurrencyScale != history.CurrencyScale ||
                plan.PolicyId != policy.PolicyId ||
                plan.PolicyVersion != policy.Version || plan.PolicyFingerprint != HistoricalReturnPolicyReader.Fingerprint(policy) || plan.ResidualRule != policy.ResidualRule ||
                plan.D03Reference != policy.D03ApprovalReference || plan.D06Reference != policy.D06ApprovalReference)
                throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
            if (prior.ReturnRequestId != excludeCaseId &&
                (prior.Status is not (ReturnRequestStatus.Rejected or ReturnRequestStatus.Cancelled) ||
                heldIds.Contains(prior.ReturnRequestId)))
                occupying.Add(plan);
        }

        return occupying;
    }

    private static HistoricalReturnLinePlan BuildHistoricalLine(HistoricalReturnBasis basis, HistoricalReturnPolicy policy,
        OrderReturnContextSnapshot order, Guid orderLineId, decimal quantity, IReadOnlyList<HistoricalReturnPlan> occupying)
    {
        var seller = basis.Seller!;
        var paid = basis.PaidSeller!;
        var line = seller.Lines.Single(x => x.OrderLineId == orderLineId);
        var physical = order.Lines.Single(x => x.OrderLineId == orderLineId);
        if (line.Quantity.StepScaled is not { } step ||
            line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.GiftItem or
                OrderHistoricalLineKind.PaidBundle or OrderHistoricalLineKind.GiftBundle) ||
            line.Kind is (OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle) &&
                policy.GiftTreatment != HistoricalGiftTreatment.KeepOrReturnZero)
            throw new ArgumentException("returns.history.unsupported");

        HistoricalReturnBundlePlan? bundle = null;
        Guid? reservation = line.InventoryReservationId;
        if (line.Bundle is { } composition)
        {
            if (policy.BundleTreatment != HistoricalBundleTreatment.WholePackageVerifiedComponents ||
                line.Quantity.Scale != 0 || step != 1 || reservation is not null || physical.ReservationId is not null ||
                line.InventoryReceiptReference is not null || composition.Components.Count is 0 or > 256 ||
                composition.Components.Any(x => x.SupplierPartyId != seller.SellerPartyId || x.Quantity.StepScaled is null))
                throw new ArgumentException("returns.history.bundle_authority");
            bundle = new HistoricalReturnBundlePlan(composition.BundleId, composition.BundleRevision,
                composition.CompositionFingerprint, composition.Components.OrderBy(x => x.ComponentId)
                    .Select(x => new HistoricalReturnBundleComponent(x.ComponentId, x.OfferId, x.VariantId, x.SupplierPartyId,
                        x.Quantity.UnitOfMeasureId, x.Quantity.Scale, x.Quantity.StepScaled!.Value, x.Quantity.QuantityScaled,
                        x.InventoryReservationId, x.InventoryReceiptReference)).ToArray());
        }
        else if (line.Kind is (OrderHistoricalLineKind.PaidBundle or OrderHistoricalLineKind.GiftBundle) ||
            reservation is null || reservation == Guid.Empty || physical.ReservationId != reservation ||
            string.IsNullOrWhiteSpace(line.InventoryReceiptReference))
            throw new ArgumentException("returns.history.physical_binding");
        if (HistoricalReturnAllocation.ToNative(physical.Quantity, line.Quantity.Scale, step) != line.Quantity.QuantityScaled)
            throw new ArgumentException("returns.history.physical_binding");
        var requested = HistoricalReturnAllocation.ToNative(quantity, line.Quantity.Scale, step);
        var buyerTax = HistoricalReturnTaxBinder.BindLine(basis, policy, line);
        if (bundle is not null) _ = bundle.Expected(line.Quantity.QuantityScaled, requested, ReturnItemCondition.Usable);
        var slices = paid.Slices.Where(x => x.OrderLineId == line.OrderLineId && x.TaxSliceId is null)
            .OrderBy(x => x.AllocationId).Select(x => new HistoricalReturnPaidSlice(x.AllocationId, x.PaidMinor)).ToArray();
        if (slices.Sum(x => x.PaidMinor) != line.NetMinor) throw new ArgumentException("returns.history.payment");
        var priorLines = occupying.SelectMany(x => x.Lines).Where(x => x.OrderLineId == line.OrderLineId).ToArray();
        if (priorLines.Any(x => x.OriginalQuantity != line.Quantity.QuantityScaled || x.Step != step ||
            x.Scale != line.Quantity.Scale || x.InventoryReservationId != reservation ||
            x.InventoryReceiptReference != line.InventoryReceiptReference || x.GiftRowId != line.Gift?.GiftRowId ||
            x.GiftCommitmentId != line.Gift?.EffectiveCommitmentId ||
            x.OfferId != line.OfferId || x.UnitOfMeasureId != line.Quantity.UnitOfMeasureId ||
            !x.PaidSlices.SequenceEqual(slices) || x.BuyerTax != buyerTax || !SameBundle(x.Bundle, bundle)))
            throw new ArgumentException("returns.history.prior_binding");
        var intervals = HistoricalReturnAllocation.Reserve(line.Quantity.QuantityScaled, step, requested,
            priorLines.SelectMany(x => x.Intervals).ToArray());
        return new HistoricalReturnLinePlan(line.OrderLineId, line.OfferId, line.Quantity.UnitOfMeasureId,
            reservation, line.InventoryReceiptReference, line.Gift?.GiftRowId, line.Gift?.EffectiveCommitmentId,
            line.Quantity.Scale, step, line.Quantity.QuantityScaled, quantity, intervals, slices, buyerTax, bundle);
    }

    private static string? BuildBundleInspection(HistoricalReturnPlan? plan, Guid orderLineId, decimal quantity,
        ReturnItemCondition condition, IReadOnlyList<HistoricalBundleObservedComponent>? observed, string errorCode)
    {
        try
        {
            var line = plan?.Lines.Single(x => x.OrderLineId == orderLineId);
            if (line?.Bundle is null)
            {
                if (observed is { Count: > 0 }) throw new ArgumentException("returns.history.unexpected_components");
                return null;
            }
            var native = HistoricalReturnAllocation.ToNative(quantity, line.Scale, line.Step);
            return line.Bundle.EncodeInspection(line.OriginalQuantity, native, condition, observed);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { throw new ContractOperationException(errorCode); }
    }

    private static bool VerifyBundleInspection(HistoricalReturnPlan? plan, Guid orderLineId, decimal quantity,
        ReturnItemCondition condition, string? evidence)
    {
        try
        {
            var line = plan?.Lines.Single(x => x.OrderLineId == orderLineId);
            return line?.Bundle is null ? evidence is null :
                line.Bundle.VerifyInspection(line.OriginalQuantity,
                    HistoricalReturnAllocation.ToNative(quantity, line.Scale, line.Step), condition, evidence);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { return false; }
    }

    private static bool SameBundle(HistoricalReturnBundlePlan? a, HistoricalReturnBundlePlan? b) =>
        a is null ? b is null : b is not null && a.BundleId == b.BundleId && a.Revision == b.Revision &&
            a.CompositionFingerprint == b.CompositionFingerprint && a.Components.SequenceEqual(b.Components);

    // Read-only estimate; creation recomputes under the owner seller-order lock. Original paid bound is NOT current
    // Payment refund balance, and concurrent creation may change eligible quantity.
    private async Task<ReturnEligibilityResult> ApplyHistoricalEligibilityAsync(ReturnEligibilityResult physical,
        OrderReturnContextSnapshot order, CancellationToken token)
    {
        var basis = await ReadHistoricalBasisAsync(order, token);
        if (basis.Status is HistoricalReturnBasisStatus.Legacy or HistoricalReturnBasisStatus.NotConfigured)
            return physical;
        var policy = _historicalPolicies?.Read(basis);
        if (policy is null || !_db.Database.IsRelational()) return BlockAll();
        IReadOnlyList<HistoricalReturnPlan> occupying;
        try { occupying = await ReadHistoricalOccupancyAsync(basis, policy, order.SellerOrderId, token); }
        catch (ContractOperationException) { return BlockAll(); }
        var lines = new List<ReturnLineEligibility>();
        foreach (var line in physical.Lines)
        {
            var original = basis.Seller!.Lines.SingleOrDefault(x => x.OrderLineId == line.OrderLineId);
            if (!physical.Eligible || line.RemainingReturnableQuantity <= 0)
            {
                lines.Add(line);
                continue;
            }
            try
            {
                if (original is null || original.Quantity.StepScaled is not { } step)
                    throw new ArgumentException("returns.history.quantity");
                var occupied = occupying.SelectMany(x => x.Lines).Where(x => x.OrderLineId == line.OrderLineId)
                    .SelectMany(x => x.Intervals).Sum(x => x.Length);
                if (occupied < 0 || occupied >= original.Quantity.QuantityScaled)
                    throw new ArgumentException("returns.history.capacity");
                var physicalNative = HistoricalReturnAllocation.ToNative(line.RemainingReturnableQuantity,
                    original.Quantity.Scale, step);
                var available = Math.Min(physicalNative, original.Quantity.QuantityScaled - occupied);
                decimal factor = 1;
                for (var i = 0; i < original.Quantity.Scale; i++) factor *= 10;
                var quantity = available / factor;
                var claim = BuildHistoricalLine(basis, policy, order, line.OrderLineId, quantity, occupying);
                var allocation = claim.AllocationsFor(quantity, policy.ResidualRule);
                var taxMinor = claim.BuyerTax is { } buyerTax
                    ? allocation.Where(x => x.AllocationId == buyerTax.PaymentAllocationId).Sum(x => x.Minor) : 0;
                lines.Add(line with
                {
                    RemainingReturnableQuantity = quantity,
                    HistoricalMoney = new HistoricalReturnLineEligibility(claim.PaidSlices.Sum(x => x.PaidMinor),
                        allocation.Sum(x => x.Minor) - taxMinor, basis.History!.CurrencyScale,
                        original.Quantity.Scale, original.Quantity.QuantityScaled, occupied, available,
                        original.Kind is OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle, claim.BuyerTax?.OriginalTaxMinor ?? 0, taxMinor),
                });
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
            {
                lines.Add(line with { RemainingReturnableQuantity = 0,
                    BlockerCode = ReturnEligibilityReasonCodes.NonReturnable });
            }
        }
        var eligible = physical.Eligible && lines.Any(x => x.RemainingReturnableQuantity > 0);
        return physical with { Eligible = eligible, Lines = lines,
            ReasonCode = physical.Eligible && !eligible ? ReturnEligibilityReasonCodes.NonReturnable : physical.ReasonCode };

        ReturnEligibilityResult BlockAll() => physical with
        {
            Eligible = false, ReasonCode = ReturnEligibilityReasonCodes.NonReturnable,
            Lines = physical.Lines.Select(x => x with { RemainingReturnableQuantity = 0,
                BlockerCode = ReturnEligibilityReasonCodes.NonReturnable }).ToArray(),
        };
    }
}
