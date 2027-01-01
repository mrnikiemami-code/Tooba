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

    // Only Returns-owned facts are read inside the existing seller-order serialization scope.
    private async Task<HistoricalReturnPlan> BuildHistoricalPlanAsync(HistoricalReturnBasis basis,
        HistoricalReturnPolicy policy, OrderReturnContextSnapshot order, CreateReturnCommand command, CancellationToken token)
    {
        var history = basis.History!;
        var seller = basis.Seller!;
        var payment = basis.Payment!;
        var paid = basis.PaidSeller!;
        if (command.RefundDestination != RefundDestination.OriginalPayment || !_db.Database.IsRelational())
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);

        var previous = await _db.ReturnRequests.AsNoTracking().Where(x => x.SellerOrderId == order.SellerOrderId)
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
        // A rejected/cancelled case with any physical receipt remains reserved until physical custody is proved
        // complete by the existing owner projection. No released status alone frees a monetary interval.
        var withReceipts = await _db.ReturnReceipts.AsNoTracking().Where(x => releasedIds.Contains(x.ReturnRequestId))
            .Select(x => x.ReturnRequestId).Distinct().ToListAsync(token);
        var heldIds = live.Concat(attempts).ToHashSet();
        foreach (var id in withReceipts.Where(x => !heldIds.Contains(x)))
        {
            var prior = previous.Single(x => x.ReturnRequestId == id);
            var snapshot = await MapSnapshotAsync(prior, token);
            if (snapshot.Receiving is not { IsCoherent: true } || snapshot.Resolution is not { IsComplete: true } resolution ||
                resolution.Lines.Any(x => x.Accepted > 0 || ReturnResolutionPolicy.OwedCustody(x, snapshot.Custody) > 0))
                heldIds.Add(id);
        }
        var occupying = new List<HistoricalReturnPlan>();
        foreach (var prior in previous)
        {
            var plan = DecodeHistorical(prior);
            // Changing the current policy, payment evidence or snapshot cannot re-slice old allocations.
            if (plan.SnapshotFingerprint != history.SnapshotFingerprint || plan.SellerFingerprint != seller.SellerSnapshotFingerprint ||
                plan.PaymentFingerprint != payment.PaymentEvidenceFingerprint || plan.PolicyId != policy.PolicyId ||
                plan.PolicyVersion != policy.Version || plan.PolicyFingerprint != HistoricalReturnPolicyReader.Fingerprint(policy) || plan.ResidualRule != policy.ResidualRule ||
                plan.D03Reference != policy.D03ApprovalReference || plan.D06Reference != policy.D06ApprovalReference)
                throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
            if (prior.Status is not (ReturnRequestStatus.Rejected or ReturnRequestStatus.Cancelled) ||
                heldIds.Contains(prior.ReturnRequestId))
                occupying.Add(plan);
        }

        var lines = new List<HistoricalReturnLinePlan>();
        try
        {
            foreach (var item in command.Items.OrderBy(x => x.OrderLineId))
            {
                var line = seller.Lines.Single(x => x.OrderLineId == item.OrderLineId);
                var physical = order.Lines.Single(x => x.OrderLineId == item.OrderLineId);
                // Current physical custody operates on one actual ordinary reservation, never a fake parent
                // reservation for a bundle. Component custody/whole-package policy must be delivered by its owner.
                if (line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.GiftItem) ||
                    line.Bundle is not null || line.InventoryReservationId is not { } reservation ||
                    reservation == Guid.Empty || physical.ReservationId != reservation ||
                    string.IsNullOrWhiteSpace(line.InventoryReceiptReference) ||
                    line.Quantity.StepScaled is not { } step ||
                    line.Taxes.Any(x => x.TaxMinor != 0) ||
                    line.Kind == OrderHistoricalLineKind.GiftItem && policy.GiftTreatment != HistoricalGiftTreatment.KeepOrReturnZero)
                    throw new ArgumentException("returns.history.unsupported");
                if (HistoricalReturnAllocation.ToNative(physical.Quantity, line.Quantity.Scale, step) != line.Quantity.QuantityScaled)
                    throw new ArgumentException("returns.history.physical_binding");
                var requested = HistoricalReturnAllocation.ToNative(item.Quantity, line.Quantity.Scale, step);
                var slices = paid.Slices.Where(x => x.OrderLineId == line.OrderLineId && x.TaxSliceId is null)
                    .OrderBy(x => x.AllocationId).Select(x => new HistoricalReturnPaidSlice(x.AllocationId, x.PaidMinor)).ToArray();
                if (slices.Sum(x => x.PaidMinor) != line.NetMinor) throw new ArgumentException("returns.history.payment");
                var priorLines = occupying.SelectMany(x => x.Lines).Where(x => x.OrderLineId == line.OrderLineId).ToArray();
                if (priorLines.Any(x => x.OriginalQuantity != line.Quantity.QuantityScaled || x.Step != step ||
                    x.Scale != line.Quantity.Scale || x.InventoryReservationId != reservation ||
                    x.OfferId != line.OfferId || x.UnitOfMeasureId != line.Quantity.UnitOfMeasureId ||
                    !x.PaidSlices.SequenceEqual(slices)))
                    throw new ArgumentException("returns.history.prior_binding");
                var intervals = HistoricalReturnAllocation.Reserve(line.Quantity.QuantityScaled, step, requested,
                    priorLines.SelectMany(x => x.Intervals).ToArray());
                lines.Add(new HistoricalReturnLinePlan(line.OrderLineId, line.OfferId, line.Quantity.UnitOfMeasureId,
                    reservation, line.InventoryReceiptReference, line.Gift?.GiftRowId, line.Gift?.EffectiveCommitmentId,
                    line.Quantity.Scale, step, line.Quantity.QuantityScaled, item.Quantity, intervals, slices));
            }
            var plan = new HistoricalReturnPlan(history.CheckoutId, seller.SellerOrderId, history.SnapshotFingerprint,
                seller.SellerSnapshotFingerprint, payment.PaymentEvidenceFingerprint, payment.PaymentId, payment.AttemptId,
                history.Currency, history.CurrencyScale, policy.PolicyId, policy.Version, HistoricalReturnPolicyReader.Fingerprint(policy), policy.D03ApprovalReference,
                policy.D06ApprovalReference, policy.ResidualRule, lines);
            _ = plan.Money(plan.TotalMinor());
            return plan;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            throw new ContractOperationException(ReturnsErrorCodes.RecoveryEvidenceConflict);
        }
    }
}
