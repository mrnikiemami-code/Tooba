import { type ReturnItem, type RefundAttempt, type RefundDestination, type ReturnSnapshot, type ReturnDecisionRevision, type ReturnResolutionLine, type ReturnResolution, type ReturnCustody, type ReturnCorrectionAssessment, type ReturnReceivingLine, type ReturnReceivingSummary, type ReturnWorkDescription, type ReturnReceiptLine, type ReturnReceiptOccurrence, type ReturnListRow, type ReturnWorkQueueLine, type ReturnWorkQueueRow, type AdminReturnWorkCounts, type CustomerReturnEligibilityLine, type CustomerReturnEligibilitySnapshot } from "./return-contracts.ts";
import { normalizeRefundDestination, formatUnitLabel } from "./return-presentation.ts";

export function record(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

export function prop(item: Record<string, unknown>, camel: string, pascal: string): unknown {
  return item[camel] ?? item[pascal];
}

export function text(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

export function number(value: unknown): number {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : 0;
}

function nullableText(value: unknown): string | null {
  return value == null || String(value).length === 0 ? null : String(value);
}

/** TB-275: a genuinely absent numeric fact stays null instead of being coerced into a believable zero. */
function nullableNumber(value: unknown): number | null {
  if (value == null || value === "") return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

function bool(value: unknown): boolean {
  return value === true || value === "true";
}

function mapReturnWork(value: unknown): ReturnWorkDescription | null {
  const work = record(value);
  if (!work) return null;
  const category = text(prop(work, "categoryCode", "CategoryCode")).trim();
  if (!category) return null;
  return {
    category,
    blockerCode: nullableText(prop(work, "blockerCode", "BlockerCode")),
    pendingRefundAttemptId: nullableText(prop(work, "pendingRefundAttemptId", "PendingRefundAttemptId")),
    failedRefundAttemptId: nullableText(prop(work, "failedRefundAttemptId", "FailedRefundAttemptId")),
    canRecordReceipt: bool(prop(work, "canRecordReceipt", "CanRecordReceipt")),
    canDecide: bool(prop(work, "canDecide", "CanDecide")),
    canResumeRefund: bool(prop(work, "canResumeRefund", "CanResumeRefund")),
    canRetryRefund: bool(prop(work, "canRetryRefund", "CanRetryRefund")),
    canSettlePhysical: bool(prop(work, "canSettlePhysical", "CanSettlePhysical")),
    canStartRefund: bool(prop(work, "canStartRefund", "CanStartRefund")),
    isOpen: bool(prop(work, "isOpen", "IsOpen")),
    needsOperator: bool(prop(work, "needsOperator", "NeedsOperator")),
    actionCodes: stringList(prop(work, "actionCodes", "ActionCodes")),
  };
}

function mapReturnReceiving(value: unknown): ReturnReceivingSummary | null {
  const receiving = record(value);
  if (!receiving) return null;
  const linesRaw = prop(receiving, "lines", "Lines");
  return {
    lines: Array.isArray(linesRaw)
      ? linesRaw.flatMap((raw): ReturnReceivingLine[] => {
          const line = record(raw);
          const returnItemId = text(prop(line ?? {}, "returnItemId", "ReturnItemId"));
          if (!line || !returnItemId) return [];
          return [{
            returnItemId,
            requested: number(prop(line, "requested", "Requested")),
            received: number(prop(line, "received", "Received")),
            usable: number(prop(line, "usable", "Usable")),
            damaged: number(prop(line, "damaged", "Damaged")),
          }];
        })
      : [],
    isComplete: bool(prop(receiving, "isComplete", "IsComplete")),
    isCoherent: bool(prop(receiving, "isCoherent", "IsCoherent")),
  };
}

function mapReturnReceiptLine(value: unknown): ReturnReceiptLine | null {
  const line = record(value);
  if (!line) return null;
  const returnItemId = text(prop(line, "returnItemId", "ReturnItemId"));
  if (!returnItemId) return null;
  return {
    returnItemId,
    quantity: number(prop(line, "quantity", "Quantity")),
    condition: text(prop(line, "condition", "Condition"), "Usable"),
  };
}

function mapReturnReceiptOccurrence(value: unknown): ReturnReceiptOccurrence | null {
  const occurrence = record(value);
  if (!occurrence) return null;
  const returnReceiptId = text(prop(occurrence, "returnReceiptId", "ReturnReceiptId"));
  if (!returnReceiptId) return null;
  const linesRaw = prop(occurrence, "lines", "Lines");
  return {
    returnReceiptId,
    occurrenceKey: text(prop(occurrence, "occurrenceKey", "OccurrenceKey")),
    recordedByUserId: text(prop(occurrence, "recordedByUserId", "RecordedByUserId")),
    recordedAt: text(prop(occurrence, "recordedAt", "RecordedAt")),
    lines: Array.isArray(linesRaw)
      ? linesRaw.map(mapReturnReceiptLine).filter((row): row is ReturnReceiptLine => row !== null)
      : [],
  };
}

function mapReturnItem(value: unknown): ReturnItem | null {
  const item = record(value);
  if (!item) return null;
  const returnItemId = text(prop(item, "returnItemId", "ReturnItemId"));
  const orderLineId = text(prop(item, "orderLineId", "OrderLineId"));
  if (!returnItemId || !orderLineId) return null;
  return {
    returnItemId,
    orderLineId,
    quantity: number(prop(item, "quantity", "Quantity")),
    unitPriceSnapshot: number(prop(item, "unitPriceSnapshot", "UnitPriceSnapshot")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    reservationId: nullableText(prop(item, "reservationId", "ReservationId")),
    condition: text(prop(item, "condition", "Condition"), "Usable"),
    dispositionCondition: nullableText(prop(item, "dispositionCondition", "DispositionCondition")),
    // TB-277: the stored physical disposition is its own field on the owning detail read; it is never inferred from
    // the money status or from the received quantities.
    disposition: nullableText(prop(item, "disposition", "Disposition")),
    saleableRestockedQuantity: nullableNumber(prop(item, "saleableRestockedQuantity", "SaleableRestockedQuantity")),
    sourceShipmentId: nullableText(prop(item, "sourceShipmentId", "SourceShipmentId")),
    sourceReceiptId: nullableText(prop(item, "sourceReceiptId", "SourceReceiptId")),
    // TB-276: operator display facts resolved by the owning admin detail read; absent stays unknown, never invented.
    productLabel: nullableText(prop(item, "productLabel", "ProductLabel")),
    unitLabel: nullableText(prop(item, "unitLabel", "UnitLabel")),
    // TB-277: unit precision of this line, answered by the owning order line read (null when it did not answer).
    unitDecimalPlaces: nullableNumber(prop(item, "unitDecimalPlaces", "UnitDecimalPlaces")),
  };
}

function mapRefundAttempt(value: unknown): RefundAttempt | null {
  const item = record(value);
  if (!item) return null;
  const refundAttemptId = text(prop(item, "refundAttemptId", "RefundAttemptId"));
  const paymentId = text(prop(item, "paymentId", "PaymentId"));
  if (!refundAttemptId || !paymentId) return null;
  return {
    refundAttemptId,
    paymentId,
    amount: number(prop(item, "amount", "Amount")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    status: text(prop(item, "status", "Status")),
    idempotencyKey: text(prop(item, "idempotencyKey", "IdempotencyKey")),
    providerReference: nullableText(prop(item, "providerReference", "ProviderReference")),
    failureCode: nullableText(prop(item, "failureCode", "FailureCode")),
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    completedAt: nullableText(prop(item, "completedAt", "CompletedAt")),
  };
}

/** snapshot مرجوعی را از JSON Host نگاشت می‌کند. */
export function mapReturnSnapshot(value: unknown): ReturnSnapshot | null {
  const item = record(value);
  if (!item) return null;
  const returnRequestId = text(prop(item, "returnRequestId", "ReturnRequestId"));
  if (!returnRequestId) return null;
  const itemsRaw = prop(item, "items", "Items");
  const attemptsRaw = prop(item, "refundAttempts", "RefundAttempts");
  return {
    returnRequestId,
    sellerOrderId: text(prop(item, "sellerOrderId", "SellerOrderId")),
    checkoutId: text(prop(item, "checkoutId", "CheckoutId")),
    sellerPartyId: text(prop(item, "sellerPartyId", "SellerPartyId")),
    requestedByUserId: text(prop(item, "requestedByUserId", "RequestedByUserId")),
    status: text(prop(item, "status", "Status")),
    reason: nullableText(prop(item, "reason", "Reason")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    refundAmount: number(prop(item, "refundAmount", "RefundAmount")),
    paymentId: nullableText(prop(item, "paymentId", "PaymentId")),
    destination: normalizeRefundDestination(
      prop(item, "refundDestination", "RefundDestination") ?? prop(item, "destination", "Destination"),
    ),
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    updatedAt: text(prop(item, "updatedAt", "UpdatedAt")),
    items: Array.isArray(itemsRaw)
      ? itemsRaw.map(mapReturnItem).filter((row): row is ReturnItem => row !== null)
      : [],
    refundAttempts: Array.isArray(attemptsRaw)
      ? attemptsRaw.map(mapRefundAttempt).filter((row): row is RefundAttempt => row !== null)
      : [],
    origin: text(prop(item, "origin", "Origin"), "CustomerDelivered"),
    sourceFulfillmentId: nullableText(prop(item, "sourceFulfillmentId", "SourceFulfillmentId")),
    sourceShipmentId: nullableText(prop(item, "sourceShipmentId", "SourceShipmentId")),
    sourceReceiptId: nullableText(prop(item, "sourceReceiptId", "SourceReceiptId")),
    sourceClaimId: nullableText(prop(item, "sourceClaimId", "SourceClaimId")),
    closurePhase: text(prop(item, "closurePhase", "ClosurePhase"), "None"),
    obligationClosedAt: nullableText(prop(item, "obligationClosedAt", "ObligationClosedAt")),
    stockSettledAt: nullableText(prop(item, "stockSettledAt", "StockSettledAt")),
    releasedHeldQuantity: number(prop(item, "releasedHeldQuantity", "ReleasedHeldQuantity")),
    decisionReason: nullableText(prop(item, "decisionReason", "DecisionReason")),
    recordedDecision: nullableText(prop(item, "recordedDecision", "RecordedDecision")),
    receipts: Array.isArray(prop(item, "receipts", "Receipts"))
      ? (prop(item, "receipts", "Receipts") as unknown[])
          .map(mapReturnReceiptOccurrence)
          .filter((row): row is ReturnReceiptOccurrence => row !== null)
      : [],
    receiving: mapReturnReceiving(prop(item, "receiving", "Receiving")),
    work: mapReturnWork(prop(item, "work", "Work")),
    effectiveDecision: nullableText(prop(item, "effectiveDecision", "EffectiveDecision")),
    decisionVersion: integerValue(prop(item, "decisionVersion", "DecisionVersion")),
    decisionHistory: Array.isArray(prop(item, "decisionHistory", "DecisionHistory"))
      ? (prop(item, "decisionHistory", "DecisionHistory") as unknown[])
          .map(mapReturnDecisionRevision)
          .filter((row): row is ReturnDecisionRevision => row !== null)
      : [],
    resolution: mapReturnResolution(prop(item, "resolution", "Resolution")),
    approvedAmount: nullableNumber(prop(item, "approvedAmount", "ApprovedAmount")),
    custody: Array.isArray(prop(item, "custody", "Custody"))
      ? (prop(item, "custody", "Custody") as unknown[])
          .map(mapReturnCustody)
          .filter((row): row is ReturnCustody => row !== null)
      : [],
    correction: mapReturnCorrection(prop(item, "correction", "Correction")),
  };
}

function integerValue(value: unknown): number {
  const parsed = number(value);
  return Number.isFinite(parsed) ? Math.trunc(parsed) : 0;
}

/** TB-279: one appended decision/correction fact. */
export function mapReturnDecisionRevision(value: unknown): ReturnDecisionRevision | null {
  const row = record(value);
  if (!row) return null;
  const decision = text(prop(row, "decision", "Decision"), "");
  if (!decision) return null;
  return {
    version: integerValue(prop(row, "version", "Version")),
    decision,
    reason: nullableText(prop(row, "reason", "Reason")),
    actorUserId: text(prop(row, "actorUserId", "ActorUserId"), ""),
    recordedAt: text(prop(row, "recordedAt", "RecordedAt"), ""),
  };
}

/** TB-279: the reviewed per-item/condition split of one line. */
export function mapReturnResolutionLine(value: unknown): ReturnResolutionLine | null {
  const row = record(value);
  if (!row) return null;
  return {
    returnItemId: text(prop(row, "returnItemId", "ReturnItemId"), ""),
    requested: number(prop(row, "requested", "Requested")),
    received: number(prop(row, "received", "Received")),
    usable: number(prop(row, "usable", "Usable")),
    damaged: number(prop(row, "damaged", "Damaged")),
    accepted: number(prop(row, "accepted", "Accepted")),
    rejected: number(prop(row, "rejected", "Rejected")),
    acceptedUsable: number(prop(row, "acceptedUsable", "AcceptedUsable")),
    acceptedDamaged: number(prop(row, "acceptedDamaged", "AcceptedDamaged")),
    rejectedReceivedUsable: number(prop(row, "rejectedReceivedUsable", "RejectedReceivedUsable")),
    rejectedReceivedDamaged: number(prop(row, "rejectedReceivedDamaged", "RejectedReceivedDamaged")),
    rejectedUnreceived: number(prop(row, "rejectedUnreceived", "RejectedUnreceived")),
    reason: nullableText(prop(row, "reason", "Reason")),
    version: integerValue(prop(row, "version", "Version")),
  };
}

/** TB-279: the effective reviewed resolution plan of a case. */
export function mapReturnResolution(value: unknown): ReturnResolution | null {
  const row = record(value);
  if (!row) return null;
  return {
    version: integerValue(prop(row, "version", "Version")),
    isComplete: prop(row, "isComplete", "IsComplete") === true,
    approvedAmount: number(prop(row, "approvedAmount", "ApprovedAmount")),
    fromReviewedPlan: prop(row, "fromReviewedPlan", "FromReviewedPlan") === true,
    lines: Array.isArray(prop(row, "lines", "Lines"))
      ? (prop(row, "lines", "Lines") as unknown[])
          .map(mapReturnResolutionLine)
          .filter((row): row is ReturnResolutionLine => row !== null)
      : [],
    blockerCode: nullableText(prop(row, "blockerCode", "BlockerCode")),
  };
}

/** TB-279: one recorded ACTUAL handback occurrence. */
export function mapReturnCustody(value: unknown): ReturnCustody | null {
  const row = record(value);
  if (!row) return null;
  const id = text(prop(row, "returnCustodyId", "ReturnCustodyId"), "");
  if (!id) return null;
  return {
    returnCustodyId: id,
    returnItemId: text(prop(row, "returnItemId", "ReturnItemId"), ""),
    quantity: number(prop(row, "quantity", "Quantity")),
    condition: text(prop(row, "condition", "Condition"), ""),
    recipientUserId: text(prop(row, "recipientUserId", "RecipientUserId"), ""),
    proofReference: text(prop(row, "proofReference", "ProofReference"), ""),
    proofKind: nullableText(prop(row, "proofKind", "ProofKind")),
    recordedAt: text(prop(row, "recordedAt", "RecordedAt"), ""),
  };
}

/** TB-279: whether an audited correction is available now. */
export function mapReturnCorrection(value: unknown): ReturnCorrectionAssessment | null {
  const row = record(value);
  if (!row) return null;
  return {
    canReopenForReview: prop(row, "canReopenForReview", "CanReopenForReview") === true,
    blockerCode: nullableText(prop(row, "blockerCode", "BlockerCode")),
  };
}

/** فهرست مرجوعی را برای grid نگاشت می‌کند. */
export function mapReturnList(value: unknown): ReturnListRow[] {
  const items = Array.isArray(value) ? value : [];
  return items.flatMap((raw): ReturnListRow[] => {
    const snapshot = mapReturnSnapshot(raw);
    if (!snapshot) return [];
    return [{
      id: snapshot.returnRequestId,
      returnRequestId: snapshot.returnRequestId,
      sellerOrderId: snapshot.sellerOrderId,
      checkoutId: snapshot.checkoutId,
      status: snapshot.status,
      refundAmount: snapshot.refundAmount,
      currency: snapshot.currency,
      itemCount: snapshot.items.length,
      createdAt: snapshot.createdAt,
    }];
  });
}

function stringList(raw: unknown): string[] {
  return Array.isArray(raw) ? raw.filter((x): x is string => typeof x === "string") : [];
}

/** ردیف صف کار Admin را از DTO Host نگاشت می‌کند. */
export function mapReturnWorkQueueRow(value: unknown): ReturnWorkQueueRow | null {
  const item = record(value);
  if (!item) return null;
  const returnRequestId = text(prop(item, "returnRequestId", "ReturnRequestId"));
  const checkoutId = text(prop(item, "checkoutId", "CheckoutId"));
  if (!returnRequestId || !checkoutId) return null;
  return {
    id: returnRequestId,
    returnRequestId,
    sellerOrderId: text(prop(item, "sellerOrderId", "SellerOrderId")),
    checkoutId,
    sellerPartyId: text(prop(item, "sellerPartyId", "SellerPartyId")),
    returnReference: text(prop(item, "returnReference", "ReturnReference")),
    orderReference: text(prop(item, "orderReference", "OrderReference")),
    customerDisplayName: text(prop(item, "customerDisplayName", "CustomerDisplayName")),
    sellerDisplayName: text(prop(item, "sellerDisplayName", "SellerDisplayName")),
    productLabel: text(prop(item, "productLabel", "ProductLabel")),
    quantityRequested: number(prop(item, "quantityRequested", "QuantityRequested")),
    unitLabel: formatUnitLabel(text(prop(item, "unitLabel", "UnitLabel"), "واحد")),
    returnStatus: text(prop(item, "returnStatus", "ReturnStatus")),
    refundStatus: text(prop(item, "refundStatus", "RefundStatus")),
    eligibilitySummary: text(prop(item, "eligibilitySummary", "EligibilitySummary")),
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    updatedAt: text(prop(item, "updatedAt", "UpdatedAt")),
    availableActionCodes: stringList(prop(item, "availableActionCodes", "AvailableActionCodes")),
    lines: mapReturnWorkQueueLines(prop(item, "lines", "Lines")),
    workCategory: text(prop(item, "workCategory", "WorkCategory"), "closed"),
    workBlockerCode: nullableText(prop(item, "workBlockerCode", "WorkBlockerCode")),
    needsOperator: bool(prop(item, "needsOperator", "NeedsOperator")),
    pendingRefundAttemptId: nullableText(prop(item, "pendingRefundAttemptId", "PendingRefundAttemptId")),
    failedRefundAttemptId: nullableText(prop(item, "failedRefundAttemptId", "FailedRefundAttemptId")),
  };
}

function mapReturnWorkQueueLines(raw: unknown): ReturnWorkQueueLine[] {
  if (!Array.isArray(raw)) return [];
  return raw.flatMap((value): ReturnWorkQueueLine[] => {
    const line = record(value);
    if (!line) return [];
    return [{
      productLabel: text(prop(line, "productLabel", "ProductLabel")),
      quantity: number(prop(line, "quantity", "Quantity")),
      unitLabel: formatUnitLabel(text(prop(line, "unitLabel", "UnitLabel"), "واحد")),
      condition: text(prop(line, "condition", "Condition"), "Usable"),
    }];
  });
}

/** TB-275: the pre-paging counts of one constrained queue request. */
export function mapAdminReturnWorkCounts(payload: unknown): AdminReturnWorkCounts | undefined {
  const counts = record(prop(record(payload) ?? {}, "counts", "Counts"));
  if (!counts) return undefined;
  return {
    allOpen: number(prop(counts, "allOpen", "AllOpen")),
    receiving: number(prop(counts, "receiving", "Receiving")),
    decision: number(prop(counts, "decision", "Decision")),
    refund: number(prop(counts, "refund", "Refund")),
    refundFailed: number(prop(counts, "refundFailed", "RefundFailed")),
    disposition: number(prop(counts, "disposition", "Disposition")),
    history: number(prop(counts, "history", "History")),
  };
}

/** فهرست صف کار Admin. */
export function mapReturnWorkQueueList(value: unknown): ReturnWorkQueueRow[] {
  const items = Array.isArray(value) ? value : [];
  return items.flatMap((raw) => {
    const row = mapReturnWorkQueueRow(raw);
    return row ? [row] : [];
  });
}

function mapEligibilityLine(value: unknown): CustomerReturnEligibilityLine | null {
  const line = record(value);
  if (!line) return null;
  const orderLineId = text(prop(line, "orderLineId", "OrderLineId"));
  if (!orderLineId) return null;
  return {
    orderLineId,
    productLabel: nullableText(prop(line, "productLabel", "ProductLabel")),
    unitLabel: nullableText(prop(line, "unitLabel", "UnitLabel")),
    unitDecimalPlaces: nullableNumber(prop(line, "unitDecimalPlaces", "UnitDecimalPlaces")),
    deliveredQuantity: number(prop(line, "deliveredQuantity", "DeliveredQuantity")),
    alreadyReturnedQuantity: number(prop(line, "alreadyReturnedQuantity", "AlreadyReturnedQuantity")),
    remainingReturnableQuantity: number(prop(line, "remainingReturnableQuantity", "RemainingReturnableQuantity")),
    isReturnable: bool(prop(line, "isReturnable", "IsReturnable")),
    returnWindowDays: number(prop(line, "returnWindowDays", "ReturnWindowDays")),
    returnableUntil: nullableText(prop(line, "returnableUntil", "ReturnableUntil")),
    blockerCode: nullableText(prop(line, "blockerCode", "BlockerCode")),
    selectable: bool(prop(line, "selectable", "Selectable")),
  };
}

/** TB-278: maps the eligibility read; an unusable payload is `null`, never an empty "everything blocked" snapshot. */
export function mapCustomerReturnEligibility(value: unknown): CustomerReturnEligibilitySnapshot | null {
  const item = record(value);
  if (!item) return null;
  const sellerOrderId = text(prop(item, "sellerOrderId", "SellerOrderId"));
  if (!sellerOrderId) return null;
  const linesRaw = prop(item, "lines", "Lines");
  return {
    sellerOrderId,
    checkoutId: text(prop(item, "checkoutId", "CheckoutId")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    eligible: bool(prop(item, "eligible", "Eligible")),
    reasonCode: text(prop(item, "reasonCode", "ReasonCode")),
    eligibleUntil: nullableText(prop(item, "eligibleUntil", "EligibleUntil")),
    lastDeliveredAt: nullableText(prop(item, "lastDeliveredAt", "LastDeliveredAt")),
    lines: Array.isArray(linesRaw)
      ? linesRaw.map(mapEligibilityLine).filter((row): row is CustomerReturnEligibilityLine => row !== null)
      : [],
  };
}
