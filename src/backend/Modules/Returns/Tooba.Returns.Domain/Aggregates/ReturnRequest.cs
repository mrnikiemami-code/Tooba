using Tooba.BuildingBlocks;
using Tooba.Returns.Domain.Events;
using Tooba.Returns.Domain.ValueObjects;

namespace Tooba.Returns.Domain.Aggregates;


/// <summary>
/// درخواست مرجوعی برای یک SellerOrder. aggregate root.
/// </summary>
public sealed class ReturnRequest : IHasDomainEvents
{
    private readonly DomainEventCollector _domainEvents = new();
    private readonly List<ReturnItem> _items = [];
    private readonly List<RefundAttempt> _refundAttempts = [];

    private ReturnRequest()
    {
    }

    /// <summary>شناسه درخواست.</summary>
    public Guid ReturnRequestId { get; init; }

    /// <summary>سفارش فروشنده مرجع.</summary>
    public Guid SellerOrderId { get; init; }

    /// <summary>checkout مرجع.</summary>
    public Guid CheckoutId { get; init; }

    /// <summary>فروشنده.</summary>
    public Guid SellerPartyId { get; init; }

    /// <summary>کاربر درخواست‌دهنده.</summary>
    public Guid RequestedByUserId { get; init; }

    /// <summary>کلید idempotency ایجاد.</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    /// <summary>وضعیت چرخه.</summary>
    public ReturnRequestStatus Status { get; private set; }

    /// <summary>دلیل درخواست.</summary>
    public string? Reason { get; init; }

    /// <summary>ارز refund.</summary>
    public string Currency { get; init; } = string.Empty;

    /// <summary>TB-265: origin of this case; existing rows stay customer-delivered.</summary>
    public ReturnOrigin Origin { get; private set; } = ReturnOrigin.CustomerDelivered;

    /// <summary>TB-265: owning fulfillment unit of a courier-origin case.</summary>
    public Guid? SourceFulfillmentId { get; private set; }

    /// <summary>TB-265: the returned parcel this case was created from.</summary>
    public Guid? SourceShipmentId { get; private set; }

    /// <summary>TB-265: the single physical origin receipt that is reused (never a second receive).</summary>
    public Guid? SourceReceiptId { get; private set; }

    /// <summary>TB-265: reviewed occurrence identity of the creation command (durable exact replay).</summary>
    public string? SourceOccurrenceKey { get; private set; }

    /// <summary>TB-265: the Fulfillment-owned exclusive source-quantity claim that funds this case.</summary>
    public Guid? SourceClaimId { get; private set; }

    /// <summary>TB-265: when the owning order-line delivery obligation was closed.</summary>
    public DateTimeOffset? ObligationClosedAt { get; private set; }

    /// <summary>TB-265: when the source branch was settled and its unconsumed hold released once.</summary>
    public DateTimeOffset? StockSettledAt { get; private set; }

    /// <summary>TB-265: durable closure phase so a retry resumes the exact remaining work.</summary>
    public CourierOriginClosurePhase ClosurePhase { get; private set; }

    /// <summary>TB-265: quantity actually released from an unconsumed hold for this closure.</summary>
    public decimal ReleasedHeldQuantity { get; private set; }

    /// <summary>مبلغ refund محاسبه‌شده از snapshot خطوط.</summary>
    public decimal RefundAmount { get; private set; }

    /// <summary>Immutable Returns-owned V2 native interval and historical Payment allocation claim; null for legacy.</summary>
    public string? HistoricalAllocationEvidence { get; private set; }

    /// <summary>
    /// TB-279: the reviewed APPROVED money of this case, frozen before the first financial attempt. It is derived from
    /// the accepted quantities of the reviewed resolution plan (<c>accepted × stored unit price</c>) — never from the
    /// original claim, today's price or a browser amount. <c>null</c> means no reviewed amount was ever frozen, so a
    /// case that already started money keeps its original <see cref="RefundAmount"/> as the legacy baseline.
    /// </summary>
    public decimal? ApprovedAmount { get; private set; }

    /// <summary>مقصد بازگشت وجه.</summary>
    public RefundDestination RefundDestination { get; private set; }

    /// <summary>شناسه پرداخت snapshot.</summary>
    public Guid? PaymentId { get; private set; }

    /// <summary>زمان ایجاد.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>آخرین به‌روزرسانی.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>خطوط مرجوعی.</summary>
    public IReadOnlyList<ReturnItem> Items => _items;

    /// <summary>تلاش‌های refund.</summary>
    public IReadOnlyList<RefundAttempt> RefundAttempts => _refundAttempts;

    /// <summary>رویدادهای دامنه.</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.Events;

    /// <inheritdoc />
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// TB-272 (B): order-line identity of the duplicate rule. Returns the first order line that is named more than
    /// once, or <c>null</c> when every line is named exactly once. The ordinary creation path (Directory) turns a
    /// non-null answer into its typed <c>return.duplicate_line</c> fault before any work; this aggregate repeats the
    /// same rule so a future caller cannot bypass it.
    /// </summary>
    public static Guid? FindRepeatedOrderLine(IEnumerable<Guid> orderLineIds)
    {
        ArgumentNullException.ThrowIfNull(orderLineIds);
        foreach (var group in orderLineIds.GroupBy(x => x))
        {
            if (group.Count() > 1)
            {
                return group.Key;
            }
        }

        return null;
    }

    /// <summary>
    /// درخواست مرجوعی را از snapshot خطوط می‌سازد. eligibility در Directory بررسی می‌شود.
    /// <para>
    /// TB-272-R1: this is the ORDINARY (customer-delivered) factory and it carries the ordinary invariants
    /// unconditionally — each order line is named exactly once (a repeated line would be measured against the same
    /// remaining quantity twice and would double the refunded price of one physical line) and every quantity must be
    /// exactly representable at the persisted six-decimal scale. There is deliberately no bypass parameter: the
    /// courier-origin identity (order line, condition) has its own factory, so no caller can weaken this contract.
    /// </para>
    /// </summary>
    public static ReturnRequest Create(
        Guid returnRequestId,
        Func<Guid> newId,
        Guid sellerOrderId,
        Guid checkoutId,
        Guid sellerPartyId,
        Guid requestedByUserId,
        string idempotencyKey,
        string? reason,
        string currency,
        IEnumerable<(Guid OrderLineId, decimal Quantity, decimal UnitPriceSnapshot, Guid? ReservationId)> lines,
        DateTimeOffset now,
        RefundDestination refundDestination = RefundDestination.OriginalPayment)
    {
        var requestedLines = lines as IReadOnlyList<(Guid OrderLineId, decimal Quantity, decimal UnitPriceSnapshot, Guid? ReservationId)>
            ?? lines.ToArray();
        if (FindRepeatedOrderLine(requestedLines.Select(x => x.OrderLineId)) is not null)
        {
            throw new InvalidOperationException("returns.duplicate_line");
        }

        return Build(
            returnRequestId,
            newId,
            sellerOrderId,
            checkoutId,
            sellerPartyId,
            requestedByUserId,
            idempotencyKey,
            reason,
            currency,
            requestedLines
                .Select(x => (x.OrderLineId, x.Quantity, x.UnitPriceSnapshot, x.ReservationId, ReturnItemCondition.Usable))
                .ToArray(),
            now,
            refundDestination);
    }

    /// <summary>Builds the existing physical case with an independent historical paid-allocation claim.
    /// No legacy unit price can represent a cumulative residual, so it is intentionally zero on this lane.
    /// The original payment and actual refund occurrence belong to the owner proof, not this factory.</summary>
    public static ReturnRequest CreateHistorical(Guid returnRequestId, Func<Guid> newId, Guid sellerPartyId,
        Guid requestedByUserId, string idempotencyKey, string? reason, HistoricalReturnPlan plan, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var encoded = plan.Encode();
        plan = HistoricalReturnPlan.Decode(encoded);
        var request = Create(returnRequestId, newId, plan.SellerOrderId, plan.CheckoutId, sellerPartyId,
            requestedByUserId, idempotencyKey, reason, plan.Currency,
            plan.Lines.Select(x => (x.OrderLineId, x.RequestedQuantity, 0m, (Guid?)x.InventoryReservationId)),
            now, RefundDestination.OriginalPayment);
        request.RefundAmount = plan.Money(plan.TotalMinor());
        request.HistoricalAllocationEvidence = encoded;
        return request;
    }

    /// <summary>
    /// TB-272-R1: the ONE shared construction path of a return case. It owns the invariants every caller must obey —
    /// a required idempotency key, a defined refund destination, exactly representable and positive quantities — and
    /// it is invoked only by the ordinary factory above (after its one-line-per-order-line rule) and by the
    /// courier-origin factory below (whose identity is (order line, condition) instead).
    /// </summary>
    private static ReturnRequest Build(
        Guid returnRequestId,
        Func<Guid> newId,
        Guid sellerOrderId,
        Guid checkoutId,
        Guid sellerPartyId,
        Guid requestedByUserId,
        string idempotencyKey,
        string? reason,
        string currency,
        IReadOnlyList<(Guid OrderLineId, decimal Quantity, decimal UnitPriceSnapshot, Guid? ReservationId, ReturnItemCondition Condition)> lines,
        DateTimeOffset now,
        RefundDestination refundDestination,
        Guid? sourceShipmentId = null,
        Guid? sourceReceiptId = null)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InvalidOperationException("returns.idempotency.required");
        }

        if (!Enum.IsDefined(refundDestination))
        {
            throw new InvalidOperationException("returns.refund_destination.invalid");
        }

        foreach (var line in lines)
        {
            // TB-272-R1: the persisted column is numeric(18,6). A quantity that cannot be stored exactly is refused
            // instead of being silently rounded into a different number of physical units.
            if (!PersistedReturnQuantity.IsExactlyRepresentable(line.Quantity))
            {
                throw new InvalidOperationException("returns.quantity_precision");
            }

            if (line.Quantity <= 0)
            {
                throw new InvalidOperationException("returns.qty.positive");
            }
        }

        var request = new ReturnRequest
        {
            ReturnRequestId = returnRequestId,
            SellerOrderId = sellerOrderId,
            CheckoutId = checkoutId,
            SellerPartyId = sellerPartyId,
            RequestedByUserId = requestedByUserId,
            IdempotencyKey = idempotencyKey.Trim(),
            Status = ReturnRequestStatus.Requested,
            Reason = reason?.Trim(),
            Currency = currency.Trim(),
            RefundDestination = refundDestination,
            CreatedAt = now,
            UpdatedAt = now,
        };
        foreach (var line in lines)
        {
            request._items.Add(ReturnItem.Create(
                newId(),
                request.ReturnRequestId,
                line.OrderLineId,
                line.Quantity,
                line.UnitPriceSnapshot,
                currency,
                line.ReservationId,
                line.Condition,
                sourceShipmentId,
                sourceReceiptId));
        }

        request.RefundAmount = request._items.Sum(x => x.UnitPriceSnapshot * x.Quantity);
        request._domainEvents.Add(new ReturnRequestedDomainEvent(request.ReturnRequestId, request.SellerOrderId, request.CheckoutId));
        return request;
    }

    /// <summary>خطوط بارگذاری‌شده را وصل می‌کند.</summary>
    public void AttachLoadedItems(IEnumerable<ReturnItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
    }

    /// <summary>تلاش‌های بارگذاری‌شده را وصل می‌کند.</summary>
    public void AttachLoadedRefundAttempts(IEnumerable<RefundAttempt> attempts)
    {
        _refundAttempts.Clear();
        _refundAttempts.AddRange(attempts);
    }

    /// <summary>
    /// TB-265: builds a courier-origin case from an already-received origin receipt. The physical receipt is REUSED —
    /// no second receive is invented — and every line carries its recorded condition so damaged units are never
    /// presented as healthy capacity.
    /// </summary>
    public static ReturnRequest CreateCourierOrigin(
        Guid returnRequestId,
        Func<Guid> newId,
        Guid sellerOrderId,
        Guid checkoutId,
        Guid sellerPartyId,
        Guid requestedByUserId,
        Guid sourceFulfillmentId,
        Guid sourceShipmentId,
        Guid sourceReceiptId,
        Guid sourceClaimId,
        string sourceOccurrenceKey,
        string idempotencyKey,
        string? reason,
        string currency,
        IEnumerable<(Guid OrderLineId, decimal Quantity, decimal UnitPriceSnapshot, Guid? ReservationId, ReturnItemCondition Condition)> lines,
        DateTimeOffset now,
        RefundDestination refundDestination = RefundDestination.OriginalPayment)
    {
        if (sourceFulfillmentId == Guid.Empty || sourceShipmentId == Guid.Empty || sourceReceiptId == Guid.Empty)
        {
            throw new InvalidOperationException("returns.courier_origin.source_required");
        }

        if (sourceClaimId == Guid.Empty)
        {
            throw new InvalidOperationException("returns.courier_origin.claim_required");
        }

        if (string.IsNullOrWhiteSpace(sourceOccurrenceKey))
        {
            throw new InvalidOperationException("returns.courier_origin.occurrence_required");
        }

        var request = Build(
            returnRequestId,
            newId,
            sellerOrderId,
            checkoutId,
            sellerPartyId,
            requestedByUserId,
            idempotencyKey,
            reason,
            currency,
            lines
                .Select(x => (x.OrderLineId, x.Quantity, x.UnitPriceSnapshot, x.ReservationId, x.Condition))
                .ToArray(),
            now,
            refundDestination,
            sourceShipmentId,
            sourceReceiptId);

        request.Origin = ReturnOrigin.CourierOrigin;
        request.SourceFulfillmentId = sourceFulfillmentId;
        request.SourceShipmentId = sourceShipmentId;
        request.SourceReceiptId = sourceReceiptId;
        request.SourceOccurrenceKey = sourceOccurrenceKey.Trim();
        request.SourceClaimId = sourceClaimId;
        return request;
    }

    /// <summary>TB-265: records that the owning order-line delivery obligation is closed (idempotent phase).</summary>
    public void MarkObligationClosed(DateTimeOffset now)
    {
        if (Origin != ReturnOrigin.CourierOrigin)
        {
            return;
        }

        if (ClosurePhase >= CourierOriginClosurePhase.ObligationClosed && ObligationClosedAt is not null)
        {
            return;
        }

        // Monotonic: a repeated (out-of-order) marker never moves the case backwards.
        ObligationClosedAt ??= now;
        if (ClosurePhase < CourierOriginClosurePhase.ObligationClosed)
        {
            ClosurePhase = CourierOriginClosurePhase.ObligationClosed;
        }

        UpdatedAt = now;
    }

    /// <summary>TB-265: records that the unconsumed held quantity was released exactly once.</summary>
    public void MarkStockSettled(decimal releasedQuantity, DateTimeOffset now)
    {
        if (Origin != ReturnOrigin.CourierOrigin)
        {
            return;
        }

        if (ClosurePhase >= CourierOriginClosurePhase.StockSettled && StockSettledAt is not null)
        {
            return;
        }

        // The FIRST settlement is the durable answer: a replay can never change how much was released.
        ReleasedHeldQuantity = releasedQuantity > 0 ? releasedQuantity : 0;
        StockSettledAt ??= now;
        if (ClosurePhase < CourierOriginClosurePhase.StockSettled)
        {
            ClosurePhase = CourierOriginClosurePhase.StockSettled;
        }

        UpdatedAt = now;
    }

    /// <summary>TB-265: the money phase may proceed; recorded so a replay never refunds twice.</summary>
    public void MarkRefundReleased(DateTimeOffset now)
    {
        ClosurePhase = CourierOriginClosurePhase.RefundReleased;
        UpdatedAt = now;
    }

    /// <summary>درخواست را تأیید می‌کند.</summary>
    public void Approve(Guid paymentId, DateTimeOffset now, RefundDestination? destinationOverride = null, decimal? approvedAmount = null)
    {
        if (HistoricalAllocationEvidence is not null)
            throw new ContractOperationException("return.recovery.evidence_conflict");
        EnsureStatus(ReturnRequestStatus.Requested);
        Status = ReturnRequestStatus.Approved;
        PaymentId = paymentId;
        if (approvedAmount is { } amount)
        {
            FreezeApprovedAmount(amount);
        }

        if (destinationOverride is { } dest)
        {
            if (!Enum.IsDefined(dest))
                throw new InvalidOperationException("returns.refund_destination.invalid");
            RefundDestination = dest;
        }

        UpdatedAt = now;
        _domainEvents.Add(new ReturnApprovedDomainEvent(ReturnRequestId, SellerOrderId, CheckoutId, RefundAmount, Currency));
    }

    /// <summary>
    /// TB-279: freezes the reviewed approved money exactly once, BEFORE the first financial attempt. A later pass with a
    /// different number is refused (the amount of a started refund is immutable), while the same number is a no-op.
    /// </summary>
    public void FreezeApprovedAmount(decimal amount)
    {
        if (amount < 0m)
        {
            throw new InvalidOperationException("returns.approved_amount.invalid");
        }

        if (ApprovedAmount is { } frozen)
        {
            if (frozen != amount)
            {
                throw new ContractOperationException("return.approved_amount.conflict");
            }

            return;
        }

        ApprovedAmount = amount;
    }

    /// <summary>
    /// TB-279: audited correction of an already-recorded decision. The case returns to review; the previous decision
    /// row AND the append-only revision history are untouched (the correction is a NEW fact), and no money, stock or
    /// custody effect is reversed here. Callers must prove the preconditions (no attempt, no disposition, no handback)
    /// before invoking this.
    /// </summary>
    public void ReopenForReview(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.Approved, ReturnRequestStatus.Rejected);
        Status = ReturnRequestStatus.Requested;
        PaymentId = null;
        ApprovedAmount = null;
        UpdatedAt = now;
    }

    /// <summary>درخواست را رد می‌کند.</summary>
    public void Reject(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.Requested);
        Status = ReturnRequestStatus.Rejected;
        UpdatedAt = now;
    }

    /// <summary>به RefundProcessing می‌رود.</summary>
    public void MarkRefundProcessing(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.Approved, ReturnRequestStatus.RefundFailed);
        Status = ReturnRequestStatus.RefundProcessing;
        UpdatedAt = now;
    }

    /// <summary>refund را موفق علامت می‌زند.</summary>
    public void MarkRefundSucceeded(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.RefundProcessing);
        Status = ReturnRequestStatus.Completed;
        UpdatedAt = now;
        _domainEvents.Add(new RefundSucceededDomainEvent(ReturnRequestId, SellerOrderId, PaymentId ?? Guid.Empty, ReviewableMoney, Currency));
    }

    /// <summary>refund را شکست‌خورده علامت می‌زند.</summary>
    public void MarkRefundFailed(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.RefundProcessing);
        Status = ReturnRequestStatus.RefundFailed;
        UpdatedAt = now;
    }

    /// <summary>درخواست را لغو می‌کند.</summary>
    public void Cancel(DateTimeOffset now)
    {
        EnsureStatus(ReturnRequestStatus.Requested);
        Status = ReturnRequestStatus.Cancelled;
        UpdatedAt = now;
    }

    /// <summary>تلاش refund جدید ثبت می‌کند.</summary>
    /// <para>
    /// TB-279-R1 (F2): the attempt amount is the REVIEWED approved money of the case (accepted quantities × stored unit
    /// prices) when that amount was frozen, and only falls back to the original claim for a legacy case that started
    /// money before any reviewed amount existed. A browser amount is never an input.
    /// </para>
    public RefundAttempt BeginRefundAttempt(Guid refundAttemptId, Guid paymentId, string idempotencyKey, DateTimeOffset now)
    {
        if (HistoricalAllocationEvidence is not null)
            throw new ContractOperationException("return.recovery.evidence_conflict");
        var amount = ApprovedAmount ?? RefundAmount;
        var attempt = RefundAttempt.CreatePending(refundAttemptId, ReturnRequestId, paymentId, amount, Currency, idempotencyKey, now);
        _refundAttempts.Add(attempt);
        return attempt;
    }

    /// <summary>TB-279-R1: the money this case may lawfully move — the frozen reviewed amount, else the original claim.</summary>
    public decimal ReviewableMoney => ApprovedAmount ?? RefundAmount;

    private void EnsureStatus(params ReturnRequestStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new InvalidOperationException("fulfillment.status.transition_invalid");
        }
    }
}
