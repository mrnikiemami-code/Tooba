export interface ReturnItem {
  returnItemId: string;
  orderLineId: string;
  quantity: number;
  unitPriceSnapshot: number;
  currency: string;
  reservationId: string | null;
  /** TB-265: physical condition of the received unit (Usable/Damaged), server-owned. */
  condition?: string;
  /** TB-265: recorded physical disposition once the owning restock/non-saleable decision is durable. */
  dispositionCondition?: string | null;
  /**
   * TB-277: the OWNING recorded disposition of this line (`None`/`SaleableRestock`/`DamagedNonSaleable`). It is the
   * stored physical answer — a completed money fact never implies it, and an absent value is never read as restocked.
   */
  disposition?: string | null;
  /**
   * TB-275: the EXACT inspected usable quantity this line actually restocked (null when no saleable restock was
   * recorded). A mixed line restocks only this portion, so the requested quantity never reads as wholly saleable.
   */
  saleableRestockedQuantity?: number | null;
  /** TB-265: the returned parcel this unit physically came back on. */
  sourceShipmentId?: string | null;
  /** TB-265: the single origin receipt that is reused, never re-received. */
  sourceReceiptId?: string | null;
  /**
   * TB-276: operator display facts of this line, resolved by the owning admin detail read from the Order line and
   * Catalog variant (Contracts reads). Both are null when the owning read cannot answer — the surface shows the
   * stored quantity and an honest unknown product/unit instead of inventing either, and no money/physical fact is
   * derived from them.
   */
  productLabel?: string | null;
  unitLabel?: string | null;
  /**
   * TB-277: how many decimals the ORDERING UNIT of this line accepts (0 for whole pieces, 3 for grams, …), read from
   * the owning order line snapshot. `null` means the owning read did not answer a unit precision, so the surface falls
   * back to the persisted scale instead of inventing "whole pieces".
   */
  unitDecimalPlaces?: number | null;
}

export interface RefundAttempt {
  refundAttemptId: string;
  paymentId: string;
  amount: number;
  currency: string;
  status: string;
  idempotencyKey: string;
  providerReference: string | null;
  failureCode: string | null;
  createdAt: string;
  completedAt: string | null;
}

/** مقصد بازگشت وجه تایپ‌شده — بدون free-form. */
export type RefundDestination = "OriginalPayment" | "Wallet";

export const DEFAULT_REFUND_DESTINATION: RefundDestination = "OriginalPayment";

export interface ReturnSnapshot {
  returnRequestId: string;
  sellerOrderId: string;
  checkoutId: string;
  sellerPartyId: string;
  requestedByUserId: string;
  status: string;
  reason: string | null;
  currency: string;
  refundAmount: number;
  paymentId: string | null;
  /** مقصد بازگشت وجه؛ پیش‌فرض OriginalPayment اگر Host نفرستد. */
  destination: RefundDestination;
  createdAt: string;
  updatedAt: string;
  items: ReturnItem[];
  refundAttempts: RefundAttempt[];
  /** TB-265: courier-origin case source facts (CustomerDelivered for the existing customer RMA flow). */
  origin?: string;
  sourceFulfillmentId?: string | null;
  sourceShipmentId?: string | null;
  sourceReceiptId?: string | null;
  sourceClaimId?: string | null;
  /** TB-265: durable approval phase — obligation, stock, money — never inferred on the client. */
  closurePhase?: string;
  obligationClosedAt?: string | null;
  stockSettledAt?: string | null;
  releasedHeldQuantity?: number;
  /** TB-274: the reason recorded with the winning rejection decision (null for an approval). */
  decisionReason?: string | null;
  /** TB-275: the durable "Approve"/"Reject" decision row of this case, or null when none was recorded. */
  recordedDecision?: string | null;
  /** TB-275: every recorded customer receipt occurrence, oldest first. */
  receipts?: ReturnReceiptOccurrence[];
  /** TB-274: the receiving/inspection summary, computed only from recorded receipts (null when nothing arrived). */
  receiving?: ReturnReceivingSummary | null;
  /** TB-275: the ONE work stage/action description shared by the queue and this workspace. */
  work?: ReturnWorkDescription | null;
  /** TB-279: the EFFECTIVE decision after the append-only revision history (null when a correction returned it to review). */
  effectiveDecision?: string | null;
  /** TB-279: the monotonic reviewed version of the effective decision (0 = only the legacy baseline row). */
  decisionVersion?: number;
  /** TB-279: every appended decision/correction fact, oldest first (the baseline row is not repeated). */
  decisionHistory?: ReturnDecisionRevision[];
  /** TB-279: the reviewed per-item/condition resolution plan and the approved money derived from it. */
  resolution?: ReturnResolution | null;
  /** TB-279: the frozen approved money (null until frozen). */
  approvedAmount?: number | null;
  /** TB-279: the recorded ACTUAL handbacks of rejected received goods to the owning customer. */
  custody?: ReturnCustody[];
  /** TB-279: whether an audited correction is available now, and the exact typed reason when it is not. */
  correction?: ReturnCorrectionAssessment | null;
}

/** TB-279: one appended decision/correction fact of a case (the legacy baseline row is version 0). */
export interface ReturnDecisionRevision {
  version: number;
  decision: string;
  reason: string | null;
  actorUserId: string;
  recordedAt: string;
}

/** TB-279: the reviewed accepted/rejected split of ONE requested line, PER CONDITION (TB-279-R2). */
export interface ReturnResolutionLine {
  returnItemId: string;
  requested: number;
  received: number;
  usable: number;
  damaged: number;
  accepted: number;
  rejected: number;
  /** TB-279-R2: the refundable portion of each inspected condition. */
  acceptedUsable: number;
  acceptedDamaged: number;
  /** TB-279-R2: the declined but physically received portion of each condition (owed back to the customer). */
  rejectedReceivedUsable: number;
  rejectedReceivedDamaged: number;
  /** TB-279-R2: the part of the claim that never physically arrived. */
  rejectedUnreceived: number;
  reason: string | null;
  version: number;
}

/** TB-279: the effective reviewed resolution plan of one case. */
export interface ReturnResolution {
  version: number;
  isComplete: boolean;
  approvedAmount: number;
  fromReviewedPlan: boolean;
  lines: ReturnResolutionLine[];
  blockerCode?: string | null;
}

/** TB-279: one recorded ACTUAL handback of rejected received goods. */
export interface ReturnCustody {
  returnCustodyId: string;
  returnItemId: string;
  quantity: number;
  condition: "Usable" | "Damaged" | string;
  recipientUserId: string;
  proofReference: string;
  /** TB-279-R2: the reviewed proof kind this handback rests on (operator attestation). */
  proofKind?: string | null;
  recordedAt: string;
}

/** TB-279: whether an audited correction is available, and the typed reason when it is not. */
export interface ReturnCorrectionAssessment {
  canReopenForReview: boolean;
  blockerCode: string | null;
}

/** TB-274: the inspected coverage of one requested line. */
export interface ReturnReceivingLine {
  returnItemId: string;
  requested: number;
  received: number;
  usable: number;
  damaged: number;
}

/** TB-274: the stored receiving answer; completeness and coherence are separate facts. */
export interface ReturnReceivingSummary {
  lines: ReturnReceivingLine[];
  isComplete: boolean;
  isCoherent: boolean;
}

/** TB-275: the stable operator work-stage tokens of a return case. */
export type ReturnWorkCategory =
  | "receiving"
  | "decision"
  | "refund"
  | "refund_failed"
  | "disposition"
  | "settled"
  | "closed";

/** TB-275: what the operator owes on this case, as the owning module describes it. */
export interface ReturnWorkDescription {
  category: ReturnWorkCategory | string;
  blockerCode: string | null;
  pendingRefundAttemptId: string | null;
  failedRefundAttemptId: string | null;
  canRecordReceipt: boolean;
  canDecide: boolean;
  canResumeRefund: boolean;
  canRetryRefund: boolean;
  canSettlePhysical: boolean;
  /**
   * TB-277: approval is a decision only, so an approved case with no refund attempt yet publishes this separate
   * financial action. It is the ONLY lawful way the first refund starts.
   */
  canStartRefund: boolean;
  isOpen: boolean;
  needsOperator: boolean;
  actionCodes: string[];
}

/** TB-275: one inspected line of a recorded customer receipt occurrence. */
export interface ReturnReceiptLine {
  returnItemId: string;
  quantity: number;
  condition: string;
}

/** TB-275: one recorded physical customer receipt (header + inspected lines). */
export interface ReturnReceiptOccurrence {
  returnReceiptId: string;
  occurrenceKey: string;
  recordedByUserId: string;
  recordedAt: string;
  lines: ReturnReceiptLine[];
}

export interface ReturnListRow {
  id: string;
  returnRequestId: string;
  sellerOrderId: string;
  checkoutId: string;
  status: string;
  refundAmount: number;
  currency: string;
  itemCount: number;
  createdAt: string;
}

export interface ReturnWorkQueueLine {
  productLabel: string;
  quantity: number;
  unitLabel: string;
  condition: string;
}

export interface ReturnWorkQueueRow {
  id: string;
  returnRequestId: string;
  sellerOrderId: string;
  checkoutId: string;
  sellerPartyId: string;
  returnReference: string;
  orderReference: string;
  customerDisplayName: string;
  sellerDisplayName: string;
  productLabel: string;
  quantityRequested: number;
  unitLabel: string;
  returnStatus: string;
  refundStatus: string;
  eligibilitySummary: string;
  createdAt: string;
  updatedAt: string;
  availableActionCodes: string[];
  /** TB-275: every requested line with its OWN unit, so two incompatible units are never summed. */
  lines: ReturnWorkQueueLine[];
  /** TB-275: the ONE work stage token this row owns. */
  workCategory: string;
  workBlockerCode: string | null;
  needsOperator: boolean;
  pendingRefundAttemptId: string | null;
  failedRefundAttemptId: string | null;
}

/** TB-275: the fast work-strip counts, counted before paging over the same constrained set. */
export interface AdminReturnWorkCounts {
  allOpen: number;
  receiving: number;
  decision: number;
  refund: number;
  refundFailed: number;
  disposition: number;
  history: number;
}

/**
 * TB-275: the queue selector tokens. `open` is the active work set and `history` the closed/settled set; both are
 * answered by the server's ONE classification, so a badge and its rows can never disagree.
 */
export type ReturnWorkQueueSelection =
  | "open"
  | "receiving"
  | "decision"
  | "refund"
  | "refund_failed"
  | "disposition"
  | "history";

export interface CreateReturnLineInput {
  orderLineId: string;
  quantity: number;
}

/**
 * TB-278: ONE customer-selectable line, as the owning Returns eligibility authority answers it.
 *
 * `remainingReturnableQuantity` is the exact lawful remainder (delivered slices still inside the line's own policy
 * window MINUS every quantity already occupied by an active/complete case). It is never the shipped quantity, never the
 * aggregate order status and never a browser-clock decision. `unitDecimalPlaces` is the OWNING order line's accepted
 * precision (`null` = the owning read did not answer, so the line cannot be offered a quantity at all).
 */
export interface CustomerReturnEligibilityLine {
  orderLineId: string;
  productLabel: string | null;
  unitLabel: string | null;
  unitDecimalPlaces: number | null;
  deliveredQuantity: number;
  alreadyReturnedQuantity: number;
  remainingReturnableQuantity: number;
  isReturnable: boolean;
  returnWindowDays: number;
  returnableUntil: string | null;
  /** The ONE stable reason this line cannot be selected right now (`null` = it can). */
  blockerCode: string | null;
  selectable: boolean;
}

/** TB-278: the authenticated customer's authoritative eligibility of ONE seller order of a checkout. */
export interface CustomerReturnEligibilitySnapshot {
  sellerOrderId: string;
  checkoutId: string;
  currency: string;
  eligible: boolean;
  reasonCode: string;
  eligibleUntil: string | null;
  lastDeliveredAt: string | null;
  lines: CustomerReturnEligibilityLine[];
}
