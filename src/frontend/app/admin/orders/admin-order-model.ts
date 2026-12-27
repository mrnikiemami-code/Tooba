import type { AdminReservationCycleAudit } from "../admin-reservation-cycle.ts";
import { customerDisplayName } from "../../../lib/i18n/messages.ts";

export interface AdminOrderRow {
  id: string;
  checkoutId: string;
  reference: string;
  customerDisplayName: string;
  sellerCount: number;
  sellerDisplayNames: string;
  lineCount: number;
  paymentState: string;
  status: string;
  payableAmount: number;
  currency: string;
  createdAt: string;
  supplyStatus: string;
  reservationLabel: string;
  reservationLabelEn: string;
  reservationState: string;
  reservationCycleNumber: number | null;
  reservationRetryPossible: boolean;
  reservationNeedsReacquire: boolean;
  reservationRetryLimitReached: boolean;
}

export interface AdminOrderLine {
  id: string;
  orderLineId: string | null;
  title: string;
  sellerDisplayName: string;
  quantity: number;
  unitAmount: number;
  linePayable: number;
  currency: string;
  quantityShipped: number | null;
  quantityPacked: number | null;
  quantityProcessing: number | null;
  quantityAllocated: number | null;
  imageUrl: string | null;
  operationalStatus: string | null;
  isReturnable: boolean | null;
  returnWindowDays: number | null;
  returnPolicyLabel: string | null;
  returnDeadlineDisplay: string | null;
  returnRemainingDisplay: string | null;
  returnStatusCode: string | null;
  /** TB-258: physically received usable returned quantity of this line. */
  returnedUsableQuantity?: number | null;
  /** TB-258: returned capacity still available for a new resend parcel. */
  resendableQuantity?: number | null;
  /** TB-258: quantity actually delivered through delivered parcels. */
  deliveredQuantity?: number | null;
  /** TB-262: damaged quantity physically received back on this line. */
  damagedQuantity?: number | null;
  /** TB-262: damaged quantity of this line that still awaits a durable resolution decision. */
  outstandingDamagedQuantity?: number | null;
}

export interface AdminShipmentLine {
  orderLineId: string;
  quantity: number;
  /** TB-262: damaged quantity physically received back on this parcel line. */
  damagedQuantity?: number | null;
  /** TB-262: damaged quantity of this parcel line that still awaits a decision. */
  outstandingDamagedQuantity?: number | null;
}

export interface AdminShipment {
  shipmentId: string;
  status: string;
  carrierDisplayName: string;
  trackingReference: string | null;
  itemCount: number;
  lines: AdminShipmentLine[];
  shippingMethodCode?: string | null;
  shippingMethodLabel?: string | null;
  activePackageId?: string | null;
  activePackageNumber?: string | null;
  packageLockedReasonFa?: string | null;
  canAddToConsolidatedPackage?: boolean;
  shippingGroupId?: string | null;
  /** TB-258: the failed/returned original parcel this one resends. */
  resendOfShipmentId?: string | null;
  /** TB-258: recorded post-dispatch non-delivery reason code. */
  nonDeliveryReason?: string | null;
  /** TB-258: operator note of the non-delivery attempt. */
  nonDeliveryNote?: string | null;
  /** TB-258: server-recorded non-delivery time. */
  nonDeliveredAt?: string | null;
  /** TB-258: when the carrier started returning the parcel. */
  returnStartedAt?: string | null;
  /** TB-258: when the physical origin receipt was confirmed. */
  returnedAt?: string | null;
  /** TB-258: recorded physical origin receipt lines with their condition. */
  returnReceiptLines?: AdminReturnReceiptLine[] | null;
  /**
   * TB-262-R1: the durable damaged-goods decisions of THIS returned parcel, straight from the server. They keep a
   * recorded-but-incomplete replacement actionable after a reload, without any local hint.
   */
  damagedResolutions?: AdminDamagedResolution[] | null;
  /**
   * TB-265-R1: Returns cases this returned parcel's received quantity already funds. The persisted (claim → case)
   * link survives a reload, so the parcel card can open the EXACT case instead of offering the create entry again.
   */
  courierReturnCases?: AdminCourierReturnCase[] | null;
}

/** TB-265-R1: one persisted courier-origin claim linked to an existing Returns case. */
export interface AdminCourierReturnCase {
  claimId: string;
  returnRequestId: string;
  status: string;
  linkedAt?: string | null;
}

/** TB-262-R1: one durable damaged-goods decision of a returned parcel (server-owned facts). */
export interface AdminDamagedResolution {
  damagedGoodsResolutionId: string;
  orderLineId: string;
  quantity: number;
  outcome: string;
  status: string;
  occurrenceKey: string;
  replacementShipmentId?: string | null;
}

/** TB-258: one physically received line of an origin receipt. */
export interface AdminReturnReceiptLine {
  orderLineId: string;
  quantity: number;
  condition: string;
}

export interface AdminAcceptedShippingGroup {
  shippingGroupId: string;
  sellerOrderId: string;
  sellerPartyId: string;
  methodCode: string;
  methodLabel: string;
  serviceCode: string | null;
  optionCode: string | null;
  shippingChargeSnapshot: number;
  currency: string;
  deliveryDate: string | null;
  deliveryTimeWindow: string | null;
  deliveryTimeZone: string | null;
  ownerKind: string | null;
  ownerTenantKey: string | null;
  ownerSellerPartyId: string | null;
  orderLineIds: string[];
  createParcelEligible: boolean;
  createParcelBlockReasonFa: string | null;
  payableAtCheckoutAmount: number;
  carrierCollectAmount: number;
  /** Committed transport: Manual | CarrierApi | LegacyIncomplete */
  transportMode: string;
}

export interface AdminOperationalDeliveryLine {
  orderLineId: string;
  title: string;
  remainingPackedQuantity: number;
  packedQuantity: number;
}

export interface AdminOperationalDeliveryMember {
  shippingGroupId: string;
  sellerOrderId: string;
  sellerPartyId: string;
  sellerDisplayName: string;
  orderLineIds: string[];
  createParcelEligible: boolean;
  createParcelBlockReasonFa: string | null;
  transportMode: string;
  feeAmount: number;
  currency: string;
  lines?: AdminOperationalDeliveryLine[] | null;
}

export interface AdminOperationalFeeBreakdown {
  shippingGroupId: string;
  sellerDisplayName: string;
  feeAmount: number;
  currency: string;
}

/** Server-owned operational delivery projection (TB-253). */
export interface AdminOperationalDeliveryGroup {
  operationalGroupKey: string;
  methodLabel: string;
  methodCode: string;
  serviceCode: string | null;
  optionCode: string | null;
  deliveryDate: string | null;
  deliveryTimeWindow: string | null;
  responsibilityLabelFa: string | null;
  isCrossSellerMarketplace: boolean;
  separateReasonFa: string | null;
  consolidateEligible: boolean;
  consolidateBlockReasonFa: string | null;
  combinedFeeTotal: number;
  currency: string;
  members: AdminOperationalDeliveryMember[];
  feeBreakdown: AdminOperationalFeeBreakdown[];
  actorMayManageOperations?: boolean;
  /**
   * TB-256-R1: durable planned dispatch (carrier handoff) kept distinct from the customer delivery
   * date/window. Null means the accepted evidence carries no plan (historical/legacy group).
   */
  plannedDispatch?: {
    handoffDate: string;
    handoffTimeWindow: string;
    handoffTimeZone: string | null;
    transportWorkingDays: number;
    policyVersion: number;
    distinctVariants: number;
    /**
     * TB-264: operational deadlines of the SAME accepted plan (ISO UTC instants). All three are null
     * for a legacy policy-v1 plan, so the UI renders no deadline row rather than an invented one.
     */
    preparationStartUtc?: string | null;
    transferDepartureUtc?: string | null;
    handoffDeadlineUtc?: string | null;
    preparationMinutes?: number | null;
    handoffMinutes?: number | null;
  } | null;
}

export interface AdminConsolidatedPackageMember {
  shipmentId: string;
  sellerPartyId: string;
  fulfillmentId: string;
  joinedAt: string;
  releasedAt: string | null;
}

export interface AdminConsolidatedPackage {
  consolidatedPackageId: string;
  packageNumber: string;
  status: string;
  shippingMethodCode: string;
  shippingMethodLabel: string;
  trackingReference: string | null;
  note: string | null;
  sellerCount: number;
  memberShipmentCount: number;
  createdAt: string;
  dispatchedAt: string | null;
  deliveredAt: string | null;
  cancelledAt: string | null;
  members: AdminConsolidatedPackageMember[];
}

export interface AdminSellerOrder {
  id: string;
  orderNumber: string;
  sellerDisplayName: string;
  status: string;
  paymentState: string;
  payableAmount: number;
  currency: string;
  lines: AdminOrderLine[];
  fulfillmentId: string | null;
  fulfillmentStatus: string | null;
  shipments: AdminShipment[];
}

export interface AdminSellerFinancial {
  sellerOrderId: string;
  sellerPartyId: string;
  sellerDisplayName: string;
  lineCount: number;
  grossAmount: number;
  commissionAmount: number;
  payableAmount: number;
  currency: string;
  settlementStatus: string;
}

export interface AdminFinancialEvent {
  occurredAt: string;
  eventType: string;
  amount: number;
  currency: string;
  partyDisplayName: string;
  reference: string;
  paymentMethod: string;
  status: string;
  description: string;
}

export interface AdminFinancialSummary {
  totalSellerShare: number;
  totalCommission: number;
  grossOrderProfit: number;
  payableToSellers: number;
  customerGrossAmount: number;
  shippingCost: number;
  customerDiscounts: number;
  totalReceivedFromCustomer: number;
  currency: string;
}

export interface AdminOrderDetail {
  checkoutId: string;
  reference: string;
  createdAt: string;
  status: string;
  paymentState: string;
  lineCount: number;
  sellerCount: number;
  subtotal: number;
  taxAmount: number;
  discountAmount: number;
  payableAmount: number;
  currency: string;
  recipientName: string;
  contactMobile: string;
  provinceName: string;
  cityName: string;
  postalAddress: string;
  postalCode: string;
  shippingMethodLabel: string;
  sellerOrders: AdminSellerOrder[];
  consolidatedPackages: AdminConsolidatedPackage[];
  sellerFinancials: AdminSellerFinancial[];
  financialEvents: AdminFinancialEvent[];
  financialSummary: AdminFinancialSummary;
  payment?: AdminPaymentOps | null;
  reservationCycle?: AdminReservationCycleAudit | null;
  shippingGroups?: AdminAcceptedShippingGroup[];
  operationalDeliveryGroups?: AdminOperationalDeliveryGroup[];
}


export interface AdminPaymentOps {
  paymentId: string;
  checkoutId: string;
  status: string;
  amount: number;
  currency: string;
  providerCode: string;
  providerRequestReference: string | null;
  providerTransactionReference: string | null;
  createdAt: string;
  updatedAt: string;
  completedAt: string | null;
  lastFailureCode: string | null;
  reconcileEligible: boolean;
  customerTransferReference?: string | null;
  proofMediaAssetId?: string | null;
  evidenceSubmittedAt?: string | null;
  reservationLabel?: string;
  reservationLabelEn?: string;
  reservationState?: string;
  reservationCycleNumber?: number | null;
  reservationRetryPossible?: boolean;
  reservationNeedsReacquire?: boolean;
  reservationRetryLimitReached?: boolean;
}

/** مبلغ snapshot را با رقم فارسی و واحد بازار نمایش می‌دهد. */
export function formatAdminMoney(amount: number, currency = "IRR"): string {
  const digits = new Intl.NumberFormat("fa-IR").format(amount);
  return currency === "IRR" ? `${digits} ریال` : `${digits} ${currency}`;
}

/** مبلغ را برای فیلدهای اختیاری/ناموجود «—» برمی‌گرداند. */
export function formatAdminMoneyOptional(
  amount: number | null | undefined,
  currency = "IRR",
  missing = false,
): string {
  if (missing || amount == null || !Number.isFinite(amount)) return "—";
  return formatAdminMoney(amount, currency);
}

/** کد درگاه Host را برای اپراتور فارسی می‌کند. */
export function formatAdminPaymentProvider(providerCode: string | null | undefined): string {
  const code = (providerCode ?? "").trim();
  if (!code) return "—";
  const labels: Record<string, string> = {
    wallet: "کیف پول",
    fake: "درگاه آزمایشی",
    webhook: "درگاه وب‌هوک",
    manual: "کارت به کارت",
    "fail-closed": "درگاه غیرفعال",
  };
  const normalized = code.toLowerCase();
  if (labels[normalized]) return labels[normalized];
  if (/^[0-9a-f-]{32,36}$/i.test(code)) return "کیف پول";
  return code;
}

/** مرجع قابل‌نمایش پرداخت را از snapshot عملیاتی می‌سازد. */
export function formatAdminPaymentReference(payment: AdminPaymentOps): string {
  const tx = payment.providerTransactionReference?.trim();
  if (tx) return tx;
  const req = payment.providerRequestReference?.trim();
  if (!req) return payment.paymentId.slice(0, 12);
  if (req.includes("|")) {
    const parts = req.split("|");
    if (parts[0]?.toLowerCase() === "w" && parts.length > 1) {
      return `wallet:${parts[1].slice(0, 8)}…`;
    }
  }
  return req.length > 24 ? `${req.slice(0, 24)}…` : req;
}

function isSuccessfulPaymentStatus(status: string): boolean {
  return status === "Succeeded" || status === "Captured" || status === "Paid";
}

function countOrderLines(sellerOrders: AdminSellerOrder[]): number {
  return sellerOrders.reduce((sum, order) => sum + order.lines.length, 0);
}

function countDistinctSellers(sellerOrders: AdminSellerOrder[]): number {
  const ids = new Set(sellerOrders.map((order) => order.id || order.orderNumber).filter(Boolean));
  return ids.size;
}

function synthesizeSellerFinancials(sellerOrders: AdminSellerOrder[]): AdminSellerFinancial[] {
  return sellerOrders.flatMap((order) => {
    const sellerOrderId = order.id;
    if (!sellerOrderId) return [];
    const lineCount = order.lines.length;
    const grossFromLines = order.lines.reduce((sum, line) => sum + line.linePayable, 0);
    const grossAmount = grossFromLines > 0 ? grossFromLines : order.payableAmount;
    const settlementStatus = order.paymentState === "Paid"
      ? "WaitingForSettlement"
      : "NotSettled";
    return [{
      sellerOrderId,
      sellerPartyId: "",
      sellerDisplayName: order.sellerDisplayName,
      lineCount,
      grossAmount,
      commissionAmount: 0,
      payableAmount: order.payableAmount,
      currency: order.currency,
      settlementStatus,
    }];
  });
}

function synthesizeFinancialEvents(
  detail: AdminOrderDetail,
  culture?: string,
): AdminFinancialEvent[] {
  const payment = detail.payment;
  if (!payment || !isSuccessfulPaymentStatus(payment.status)) return [];
  return [{
    occurredAt: payment.completedAt ?? payment.createdAt,
    eventType: "CustomerReceipt",
    amount: payment.amount,
    currency: payment.currency,
    partyDisplayName: customerDisplayName(detail.recipientName, culture),
    reference: formatAdminPaymentReference(payment),
    paymentMethod: formatAdminPaymentProvider(payment.providerCode),
    status: payment.status,
    description: "دریافت از مشتری",
  }];
}

function isEmptyFinancialSummary(summary: AdminFinancialSummary): boolean {
  return summary.totalSellerShare === 0
    && summary.totalCommission === 0
    && summary.payableToSellers === 0
    && summary.customerGrossAmount === 0
    && summary.totalReceivedFromCustomer === 0;
}

function synthesizeFinancialSummary(detail: AdminOrderDetail): AdminFinancialSummary {
  const sellerFinancials = detail.sellerFinancials;
  const currency = detail.currency || "IRR";
  const totalSellerShare = sellerFinancials.reduce((sum, row) => sum + row.grossAmount, 0);
  const totalCommission = sellerFinancials.reduce((sum, row) => sum + row.commissionAmount, 0);
  const payableToSellers = sellerFinancials.reduce((sum, row) => sum + row.payableAmount, 0);
  const customerGrossAmount = detail.subtotal > 0
    ? detail.subtotal
    : sellerFinancials.reduce((sum, row) => sum + row.grossAmount, 0);
  const totalReceivedFromCustomer = detail.payment?.amount
    ?? (detail.paymentState === "Paid" ? detail.payableAmount : 0);
  return {
    totalSellerShare,
    totalCommission,
    grossOrderProfit: totalCommission,
    payableToSellers,
    customerGrossAmount,
    shippingCost: 0,
    customerDiscounts: detail.discountAmount,
    totalReceivedFromCustomer,
    currency,
  };
}

/** پس از نگاشت خام، شمارنده‌ها و برش مالی را از Order/Payment تکمیل می‌کند. */
export function enrichAdminOrderDetail(detail: AdminOrderDetail, culture?: string): AdminOrderDetail {
  const sellerOrders = detail.sellerOrders;
  let lineCount = detail.lineCount;
  let sellerCount = detail.sellerCount;
  if (lineCount <= 0 && sellerOrders.length > 0) {
    lineCount = countOrderLines(sellerOrders);
  }
  if (sellerCount <= 0 && sellerOrders.length > 0) {
    sellerCount = countDistinctSellers(sellerOrders);
  }

  let sellerFinancials = detail.sellerFinancials;
  if (sellerFinancials.length === 0 && sellerOrders.length > 0) {
    sellerFinancials = synthesizeSellerFinancials(sellerOrders);
  }

  let financialEvents = detail.financialEvents.map((event) => ({
    ...event,
    paymentMethod: formatAdminPaymentProvider(event.paymentMethod),
  }));
  if (financialEvents.length === 0) {
    financialEvents = synthesizeFinancialEvents(detail, culture);
  }

  let financialSummary = detail.financialSummary;
  if (isEmptyFinancialSummary(financialSummary) && (sellerFinancials.length > 0 || detail.payment)) {
    financialSummary = synthesizeFinancialSummary({ ...detail, sellerFinancials });
  }

  return {
    ...detail,
    lineCount,
    sellerCount,
    sellerFinancials,
    financialEvents,
    financialSummary,
    consolidatedPackages: detail.consolidatedPackages ?? [],
  };
}

/** وضعیت‌های Host را برای اپراتور فارسی می‌کند. */
export function formatAdminStatus(status: string): string {
  const labels: Record<string, string> = {
    Active: "فعال",
    Published: "منتشرشده",
    Draft: "پیش‌نویس",
    Archived: "بایگانی",
    Suspended: "معلق",
    Paid: "پرداخت‌شده",
    Unpaid: "پرداخت‌نشده",
    Pending: "در انتظار",
    PendingManualConfirmation: "در انتظار تأیید واریز",
    AwaitingManualDeposit: "در انتظار تأیید واریز",
    PendingPayment: "در انتظار پرداخت",
    Submitted: "ثبت‌شده",
    ReservationRequested: "در انتظار بررسی",
    Processing: "در حال پردازش",
    Mixed: "ترکیبی",
    Cancelled: "لغو شده",
    Canceled: "لغو شده",
    Failed: "ناموفق",
    Succeeded: "موفق",
    Verified: "تأییدشده",
    Refunded: "بازگشت وجه",
    RefundCompleted: "بازگشت وجه انجام شد",
    RefundPending: "بازگشت وجه در انتظار",
    PartiallyRefunded: "بازگشت وجه جزئی",
    Authorized: "مجاز",
    Captured: "دریافت‌شده",
    Expired: "مهلت پرداخت پایان یافته",
    PaymentExpired: "مهلت پرداخت پایان یافته",
    AwaitingPaymentExpired: "مهلت پرداخت پایان یافته",
    ReadyToShip: "آماده ارسال",
    ReadyToFulfill: "آماده پردازش",
    Packed: "بسته‌بندی‌شده",
    PartialDispatched: "ارسال جزئی",
    Dispatched: "ارسال‌شده",
    InTransit: "در مسیر تحویل",
    Created: "ایجادشده",
    Shipped: "ارسال‌شده",
    Delivered: "تحویل‌شده",
    Fulfilled: "تکمیل‌شده",
    InFulfillment: "در حال ارسال",
    AwaitingShipment: "در انتظار ارسال",
    Returned: "مرجوعی",
    ReturnRequested: "مرجوعی در انتظار بررسی",
    ReturnApproved: "مرجوعی تأیید شده",
    Rejected: "ردشده",
    Approved: "تأییدشده",
    Open: "باز",
    Closed: "بسته",
    Completed: "تکمیل‌شده",
    RefundFailed: "شکست بازگشت وجه",
    RefundProcessing: "بازگشت وجه در انتظار",
    Reserved: "تأمین‌شده",
    AvailableForReacquire: "قابل تأمین",
    Unavailable: "غیرقابل تأمین",
    PartiallyUnavailable: "تأمین ناقص",
    NotApplicable: "نامرتبط",
  };
  return labels[status] ?? (status || "نامشخص");
}

/**
 * TB-261 — Persian label of a PHYSICAL shipment/parcel state.
 *
 * A parcel received back at origin is not a customer return: «مرجوعی» stays the vocabulary of the
 * delivered-customer RMA domain inside {@link formatAdminStatus}. A carrier exception inside the shipping
 * lifecycle has its own meaning, and an operator must never be shown a raw English enum instead.
 */
export function formatAdminShipmentStatus(status: string | null | undefined): string {
  const labels: Record<string, string> = {
    Created: "ایجادشده",
    Dispatched: "ارسال‌شده به حامل",
    InTransit: "در مسیر تحویل",
    PartialDispatched: "ارسال جزئی",
    Delivered: "تحویل‌شده",
    Failed: "ناموفق",
    Cancelled: "لغو شده",
    NonDelivered: "تحویل ناموفق",
    Returning: "در حال برگشت به مبدأ",
    Returned: "دریافت‌شده در مبدأ",
  };
  const key = (status ?? "").trim();
  return labels[key] ?? formatAdminStatus(key);
}

/** تاریخ Host را بدون نمایش شناسهٔ فنی به قالب فارسی تبدیل می‌کند. */
export function formatAdminDate(value: string | null | undefined): string {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? value
    : new Intl.DateTimeFormat("fa-IR", { year: "numeric", month: "2-digit", day: "2-digit" }).format(date);
}


/** برچسب ستون فروشنده: یک فروشنده → نام؛ چند فروشنده → «N فروشنده». */
export function formatOrderSellerLabel(row: Pick<AdminOrderRow, "sellerCount" | "sellerDisplayNames">): string {
  if (row.sellerCount <= 0) return "—";
  if (row.sellerCount === 1) {
    const name = row.sellerDisplayNames.trim();
    return name || "—";
  }
  return `${row.sellerCount.toLocaleString("fa-IR")} فروشنده`;
}
