
export interface FulfillmentShipmentLine {
  orderLineId: string;
  quantity: number;
}

export interface FulfillmentShipment {
  shipmentId: string;
  status: string;
  carrierDisplayName: string;
  trackingReference: string | null;
  dispatchedAt: string | null;
  deliveredAt: string | null;
  items: FulfillmentShipmentLine[];
}

export interface FulfillmentItem {
  fulfillmentItemId: string;
  orderLineId: string;
  quantityOrdered: number;
  quantityShipped: number;
  reservationId: string | null;
}

export interface FulfillmentSnapshot {
  fulfillmentId: string;
  sellerOrderId: string;
  checkoutId: string;
  sellerPartyId: string;
  status: string;
  recipientName: string;
  contactMobile: string;
  provinceName: string;
  cityName: string;
  postalAddress: string;
  postalCode: string;
  shippingMethodCode: string;
  shippingMethodLabel: string;
  items: FulfillmentItem[];
  shipments: FulfillmentShipment[];
  preferredTrackingReference?: string | null;
}

export interface FulfillmentListRow {
  id: string;
  fulfillmentId: string;
  sellerOrderId: string;
  checkoutId: string;
  sellerPartyId: string;
  sellerDisplayName: string;
  orderReference: string;
  status: string;
  recipientName: string;
  cityName: string;
  shippingMethodCode: string;
  shippingMethodLabel: string;
  itemCount: number;
  quantityOrdered: number;
  quantityShipped: number;
  shipmentCount: number;
  primaryShipmentId: string | null;
  trackingSummary: string;
  trackingReferences: string[];
  createdAt: string;
  updatedAt: string;
  availableActionCodes: string[];
  /**
   * TB-260: server-classified dispatch timing. These values are copied straight from the queue projection —
   * the browser never derives a deadline, a bucket or a "today" from its own clock or from current shipping
   * settings. Older payloads (no timing) map to the "unspecified" defaults below.
   */
  dispatchBucket: string;
  handoffWindowState: string;
  plannedHandoffDate: string | null;
  plannedHandoffWindow: string | null;
  plannedHandoffTimeZone: string | null;
  handoffPlanVariants: number;
  dispatchDeadlineUtc: string | null;
  customerReceivingDate: string | null;
  customerReceivingWindow: string | null;
  targetShippingGroupId: string | null;
  nextStepCode: string;
  nextStepLabelFa: string;
  nextStepBlockerFa: string | null;
  pendingDispatch: boolean;
  /**
   * TB-264: operational deadlines carried by the accepted plan (policy v2+). All three are nullable for
   * legacy policy-v1 plans; `preparationState` is the server's own urgency classification of them.
   */
  preparationStartUtc: string | null;
  transferDepartureUtc: string | null;
  handoffDeadlineUtc: string | null;
  preparationState: string;
  dispatchPolicyVersion: number;
  /**
   * TB-260-R1: the row IS one physical work unit, so `id` is the stable discriminated work-unit key
   * (`group:{id}` / `parcel:{id}` / `package:{id}` / `fulfillment:{id}`) — never a seller order id that two
   * rows of the same order could share. `workUnitState` is that unit's own physical state.
   */
  workUnitKey: string;
  workUnitKind: string;
  workUnitState: string;
  /** Exact parcel locator when this row is one physical parcel. */
  targetShipmentId: string | null;
  /** Exact consolidated-package locator when this row is one active common package. */
  targetPackageId: string | null;
  targetPackageNumber: string | null;
  /** Lines/quantity physically owned by THIS row's scope (never the whole seller order). */
  scopeLineCount: number;
  scopeQuantity: number;
  scopeRemainingQuantity: number;
  /**
   * TB-271: the ONE employee job stage of this physical row and the accepted instant that job answers to.
   * These are server-classified read labels; they grant nothing and the UI never derives them locally.
   */
  jobStage: string;
  jobStageLabelFa: string;
  jobTimeMeaning: string;
  jobTimeLabelFa: string;
  jobTimeUtc: string | null;
  jobTimeState: string;
  /** TB-271: 1-based human parcel position inside its whole physical group (0 = not an ordinated parcel). */
  workUnitOrdinal: number;
  workUnitOrdinalTotal: number;
}

/** TB-260-R1: the physical scopes a queue row can own. */
export type FulfillmentWorkUnitKind = "group" | "parcel" | "package" | "fulfillment";
