/**
 * کلاینت خواندنی Admin؛ هویت توسعه فقط به Host ارسال می‌شود و هیچ مجوزی در مرورگر صادر نمی‌شود.
 */
import type { GridServerQuery } from "../../design-system/data-grid/types.ts";
import { postAdminGridQuery, type AdminGridQueryResult } from "../../design-system/app-data-grid/admin-grid-query-client.ts";
import {
  emptyReservationSummary,
  type AdminReservationCycleAudit,
  type AdminReservationCycleEventView,
  type AdminReservationCycleHistoryRow,
  type AdminReservationCycleSummary,
  type AdminReservationShortageLine,
} from "./admin-reservation-cycle.ts";
import {
  ADMIN_DEV_ACTOR_HEADER,
  ADMIN_ACTOR_STORAGE_KEY,
  DEFAULT_ADMIN_ACTOR_ID,
  adminRequestHeaders,
  type AdminLoadState,
  type AdminResult,
} from "../../lib/admin/admin-result.ts";
import { parseAdminProblemErrorCode } from "./admin-error-map.ts";
import { customerDisplayName } from "../../lib/i18n/messages.ts";
export {
  ADMIN_DEV_ACTOR_HEADER,
  ADMIN_ACTOR_STORAGE_KEY,
  DEFAULT_ADMIN_ACTOR_ID,
  type AdminLoadState,
  type AdminResult,
};

import {
  enrichAdminOrderDetail,
  type AdminOrderRow,
  type AdminOrderLine,
  type AdminShipmentLine,
  type AdminShipment,
  type AdminCourierReturnCase,
  type AdminDamagedResolution,
  type AdminReturnReceiptLine,
  type AdminAcceptedShippingGroup,
  type AdminOperationalDeliveryMember,
  type AdminOperationalFeeBreakdown,
  type AdminOperationalDeliveryGroup,
  type AdminConsolidatedPackageMember,
  type AdminConsolidatedPackage,
  type AdminSellerOrder,
  type AdminSellerFinancial,
  type AdminFinancialEvent,
  type AdminFinancialSummary,
  type AdminOrderDetail,
  type AdminPaymentOps,
} from "./orders/admin-order-model.ts";
export {
  type AdminOrderRow,
  type AdminOrderLine,
  type AdminShipmentLine,
  type AdminShipment,
  type AdminCourierReturnCase,
  type AdminDamagedResolution,
  type AdminReturnReceiptLine,
  type AdminAcceptedShippingGroup,
  type AdminOperationalDeliveryLine,
  type AdminOperationalDeliveryMember,
  type AdminOperationalFeeBreakdown,
  type AdminOperationalDeliveryGroup,
  type AdminConsolidatedPackageMember,
  type AdminConsolidatedPackage,
  type AdminSellerOrder,
  type AdminSellerFinancial,
  type AdminFinancialEvent,
  type AdminFinancialSummary,
  type AdminOrderDetail,
  type AdminPaymentOps,
  formatAdminMoney,
  formatAdminMoneyOptional,
  formatAdminPaymentProvider,
  formatAdminPaymentReference,
  enrichAdminOrderDetail,
  formatAdminStatus,
  formatAdminShipmentStatus,
  formatAdminDate,
  formatOrderSellerLabel,
} from "./orders/admin-order-model.ts";

function record(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

function prop(item: Record<string, unknown>, camel: string, pascal: string): unknown {
  return item[camel] ?? item[pascal];
}

function text(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

function number(value: unknown): number {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : 0;
}

function array(value: unknown): unknown[] {
  return Array.isArray(value) ? value : [];
}

/** یک ردیف سفارش Admin را نگاشت می‌کند. */
export function mapAdminOrder(value: unknown, culture?: string): AdminOrderRow | null {
  const item = record(value);
  if (!item) return null;
  const checkoutId = text(prop(item, "checkoutId", "CheckoutId"));
  if (!checkoutId) return null;
  return {
    id: checkoutId,
    checkoutId,
    reference: text(prop(item, "reference", "Reference"), text(prop(item, "orderReference", "OrderReference"), "سفارش")),
    customerDisplayName: customerDisplayName(
      text(prop(item, "customerDisplayName", "CustomerDisplayName"), text(prop(item, "recipientName", "RecipientName"))),
      culture,
      "short",
    ),
    sellerCount: number(prop(item, "sellerCount", "SellerCount")),
    sellerDisplayNames: text(
      prop(item, "sellerDisplayNames", "SellerDisplayNames"),
      text(prop(item, "sellerDisplayName", "SellerDisplayName"), "—"),
    ),
    lineCount: number(prop(item, "lineCount", "LineCount") ?? prop(item, "itemCount", "ItemCount")),
    paymentState: text(prop(item, "paymentState", "PaymentState")),
    status: text(prop(item, "status", "Status")),
    payableAmount: number(prop(item, "payableAmount", "PayableAmount")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    createdAt: text(prop(item, "createdAt", "CreatedAt"), text(prop(item, "submittedAt", "SubmittedAt"))),
    supplyStatus: text(prop(item, "supplyStatus", "SupplyStatus"), "NotApplicable"),
    ...mapReservationSummaryFields(item),
  };
}

/** جزئیات checkout و برش‌های فروشندگان را نگاشت می‌کند. */
export function mapAdminOrderDetail(value: unknown, culture?: string): AdminOrderDetail | null {
  const item = record(value);
  if (!item) return null;
  const checkoutId = text(prop(item, "checkoutId", "CheckoutId"));
  if (!checkoutId) return null;
  const sellerOrders = array(prop(item, "sellerOrders", "SellerOrders")).flatMap((sellerValue): AdminSellerOrder[] => {
    const seller = record(sellerValue);
    if (!seller) return [];
    const sellerOrderId = text(prop(seller, "sellerOrderId", "SellerOrderId"));
    const lines = array(prop(seller, "lines", "Lines")).flatMap((lineValue, index): AdminOrderLine[] => {
      const line = record(lineValue);
      if (!line) return [];
      const orderLineId = text(prop(line, "orderLineId", "OrderLineId")) || null;
      const offerId = text(prop(line, "offerId", "OfferId"), `${sellerOrderId}-${index}`);
      const shippedRaw = prop(line, "quantityShipped", "QuantityShipped");
      const packedRaw = prop(line, "quantityPacked", "QuantityPacked");
      const processingRaw = prop(line, "quantityProcessing", "QuantityProcessing");
      const allocatedRaw = prop(line, "quantityAllocated", "QuantityAllocated");
      const isReturnableRaw = prop(line, "isReturnable", "IsReturnable");
      const windowRaw = prop(line, "returnWindowDays", "ReturnWindowDays");
      const returnedUsableRaw = prop(line, "returnedUsableQuantity", "ReturnedUsableQuantity");
      const resendableRaw = prop(line, "resendableQuantity", "ResendableQuantity");
      const deliveredRaw = prop(line, "deliveredQuantity", "DeliveredQuantity");
      const damagedRaw = prop(line, "damagedQuantity", "DamagedQuantity");
      const outstandingDamagedRaw = prop(line, "outstandingDamagedQuantity", "OutstandingDamagedQuantity");
      return [{
        id: orderLineId || offerId,
        orderLineId,
        title: text(prop(line, "title", "Title"), text(prop(line, "productTitle", "ProductTitle"), "کالای سفارش")),
        sellerDisplayName: text(prop(line, "sellerDisplayName", "SellerDisplayName"), text(prop(seller, "sellerDisplayName", "SellerDisplayName"), "فروشنده")),
        quantity: number(prop(line, "quantity", "Quantity")),
        unitAmount: number(prop(line, "unitAmount", "UnitAmount")),
        linePayable: number(prop(line, "linePayable", "LinePayable")),
        currency: text(prop(line, "currency", "Currency"), "IRR"),
        quantityShipped: shippedRaw == null || shippedRaw === "" ? null : number(shippedRaw),
        quantityPacked: packedRaw == null || packedRaw === "" ? null : number(packedRaw),
        quantityProcessing: processingRaw == null || processingRaw === "" ? null : number(processingRaw),
        quantityAllocated: allocatedRaw == null || allocatedRaw === "" ? null : number(allocatedRaw),
        imageUrl: text(prop(line, "imageUrl", "ImageUrl")) || null,
        operationalStatus: text(prop(line, "operationalStatus", "OperationalStatus")) || null,
        isReturnable: typeof isReturnableRaw === "boolean" ? isReturnableRaw : isReturnableRaw == null ? null : Boolean(isReturnableRaw),
        returnWindowDays: windowRaw == null || windowRaw === "" ? null : number(windowRaw),
        returnPolicyLabel: text(prop(line, "returnPolicyLabel", "ReturnPolicyLabel")) || null,
        returnDeadlineDisplay: text(prop(line, "returnDeadlineDisplay", "ReturnDeadlineDisplay")) || null,
        returnRemainingDisplay: text(prop(line, "returnRemainingDisplay", "ReturnRemainingDisplay")) || null,
        returnStatusCode: text(prop(line, "returnStatusCode", "ReturnStatusCode")) || null,
        returnedUsableQuantity: returnedUsableRaw == null || returnedUsableRaw === "" ? null : number(returnedUsableRaw),
        resendableQuantity: resendableRaw == null || resendableRaw === "" ? null : number(resendableRaw),
        deliveredQuantity: deliveredRaw == null || deliveredRaw === "" ? null : number(deliveredRaw),
        damagedQuantity: damagedRaw == null || damagedRaw === "" ? null : number(damagedRaw),
        outstandingDamagedQuantity: outstandingDamagedRaw == null || outstandingDamagedRaw === ""
          ? null
          : number(outstandingDamagedRaw),
      }];
    });
    const shipments = array(prop(seller, "shipments", "Shipments")).flatMap((raw): AdminShipment[] => {
      const row = record(raw);
      if (!row) return [];
      const shipmentId = text(prop(row, "shipmentId", "ShipmentId"));
      if (!shipmentId) return [];
      return [{
        shipmentId,
        status: text(prop(row, "status", "Status")),
        carrierDisplayName: text(prop(row, "carrierDisplayName", "CarrierDisplayName"), "—"),
        trackingReference: text(prop(row, "trackingReference", "TrackingReference")) || null,
        itemCount: number(prop(row, "itemCount", "ItemCount")),
        lines: array(prop(row, "lines", "Lines")).flatMap((lineRaw): AdminShipmentLine[] => {
          const line = record(lineRaw);
          if (!line) return [];
          const orderLineId = text(prop(line, "orderLineId", "OrderLineId"));
          if (!orderLineId) return [];
          const damagedRawLine = prop(line, "damagedQuantity", "DamagedQuantity");
          const outstandingDamagedRawLine = prop(line, "outstandingDamagedQuantity", "OutstandingDamagedQuantity");
          return [{
            orderLineId,
            quantity: number(prop(line, "quantity", "Quantity")),
            damagedQuantity: damagedRawLine == null || damagedRawLine === "" ? null : number(damagedRawLine),
            outstandingDamagedQuantity: outstandingDamagedRawLine == null || outstandingDamagedRawLine === ""
              ? null
              : number(outstandingDamagedRawLine),
          }];
        }),
        shippingMethodCode: text(prop(row, "shippingMethodCode", "ShippingMethodCode")) || null,
        shippingMethodLabel: text(prop(row, "shippingMethodLabel", "ShippingMethodLabel")) || null,
        activePackageId: text(prop(row, "activePackageId", "ActivePackageId")) || null,
        activePackageNumber: text(prop(row, "activePackageNumber", "ActivePackageNumber")) || null,
        packageLockedReasonFa: text(prop(row, "packageLockedReasonFa", "PackageLockedReasonFa")) || null,
        canAddToConsolidatedPackage: Boolean(prop(row, "canAddToConsolidatedPackage", "CanAddToConsolidatedPackage")),
        shippingGroupId: text(prop(row, "shippingGroupId", "ShippingGroupId")) || null,
        resendOfShipmentId: text(prop(row, "resendOfShipmentId", "ResendOfShipmentId")) || null,
        nonDeliveryReason: text(prop(row, "nonDeliveryReason", "NonDeliveryReason")) || null,
        nonDeliveryNote: text(prop(row, "nonDeliveryNote", "NonDeliveryNote")) || null,
        nonDeliveredAt: text(prop(row, "nonDeliveredAt", "NonDeliveredAt")) || null,
        returnStartedAt: text(prop(row, "returnStartedAt", "ReturnStartedAt")) || null,
        returnedAt: text(prop(row, "returnedAt", "ReturnedAt")) || null,
        returnReceiptLines: array(prop(row, "returnReceiptLines", "ReturnReceiptLines")).flatMap(
          (receiptRaw): AdminReturnReceiptLine[] => {
            const receiptLine = record(receiptRaw);
            if (!receiptLine) return [];
            const orderLineId = text(prop(receiptLine, "orderLineId", "OrderLineId"));
            if (!orderLineId) return [];
            return [{
              orderLineId,
              quantity: number(prop(receiptLine, "quantity", "Quantity")),
              condition: text(prop(receiptLine, "condition", "Condition"), "Usable"),
            }];
          },
        ),
        // TB-262-R1: the server-owned durable decisions of this parcel, mapped with the EXACT occurrence key so a
        // pending replacement can be resumed verbatim after a reload.
        damagedResolutions: array(prop(row, "damagedResolutions", "DamagedResolutions")).flatMap(
          (resolutionRaw): AdminDamagedResolution[] => {
            const resolution = record(resolutionRaw);
            if (!resolution) return [];
            const resolutionId = text(prop(resolution, "damagedGoodsResolutionId", "DamagedGoodsResolutionId"));
            const orderLineId = text(prop(resolution, "orderLineId", "OrderLineId"));
            if (!resolutionId || !orderLineId) return [];
            return [{
              damagedGoodsResolutionId: resolutionId,
              orderLineId,
              quantity: number(prop(resolution, "quantity", "Quantity")),
              outcome: text(prop(resolution, "outcome", "Outcome")),
              status: text(prop(resolution, "status", "Status")),
              occurrenceKey: text(prop(resolution, "occurrenceKey", "OccurrenceKey")),
              replacementShipmentId: text(prop(resolution, "replacementShipmentId", "ReplacementShipmentId")) || null,
            }];
          },
        ),
        // TB-265-R1: the persisted claim → case links of this returned parcel, so the parcel card never offers a
        // duplicate create after a reload and can navigate to the exact existing case.
        courierReturnCases: array(prop(row, "courierReturnCases", "CourierReturnCases")).flatMap(
          (caseRaw): AdminCourierReturnCase[] => {
            const linked = record(caseRaw);
            if (!linked) return [];
            const claimId = text(prop(linked, "claimId", "ClaimId"));
            const returnRequestId = text(prop(linked, "returnRequestId", "ReturnRequestId"));
            if (!claimId || !returnRequestId) return [];
            return [{
              claimId,
              returnRequestId,
              status: text(prop(linked, "status", "Status"), "Requested"),
              linkedAt: text(prop(linked, "linkedAt", "LinkedAt")) || null,
            }];
          },
        ),
      }];
    });
    return [{
      id: sellerOrderId || text(prop(seller, "orderNumber", "OrderNumber")),
      orderNumber: text(prop(seller, "orderNumber", "OrderNumber"), "سفارش فروشنده"),
      sellerDisplayName: text(prop(seller, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
      status: text(prop(seller, "status", "Status")),
      paymentState: text(prop(seller, "paymentState", "PaymentState")),
      payableAmount: number(prop(seller, "payableAmount", "PayableAmount")),
      currency: text(prop(seller, "currency", "Currency"), "IRR"),
      lines,
      fulfillmentId: text(prop(seller, "fulfillmentId", "FulfillmentId")) || null,
      fulfillmentStatus: text(prop(seller, "fulfillmentStatus", "FulfillmentStatus")) || null,
      shipments,
    }];
  });
  const shippingGroups = array(prop(item, "shippingGroups", "ShippingGroups")).flatMap((raw): AdminAcceptedShippingGroup[] => {
    const row = record(raw);
    if (!row) return [];
    const shippingGroupId = text(prop(row, "shippingGroupId", "ShippingGroupId"));
    const sellerOrderId = text(prop(row, "sellerOrderId", "SellerOrderId"));
    if (!shippingGroupId || !sellerOrderId) return [];
    return [{
      shippingGroupId,
      sellerOrderId,
      sellerPartyId: text(prop(row, "sellerPartyId", "SellerPartyId")),
      methodCode: text(prop(row, "methodCode", "MethodCode")),
      methodLabel: text(prop(row, "methodLabel", "MethodLabel"), "—"),
      serviceCode: text(prop(row, "serviceCode", "ServiceCode")) || null,
      optionCode: text(prop(row, "optionCode", "OptionCode")) || null,
      shippingChargeSnapshot: number(prop(row, "shippingChargeSnapshot", "ShippingChargeSnapshot")),
      currency: text(prop(row, "currency", "Currency"), "IRR"),
      deliveryDate: text(prop(row, "deliveryDate", "DeliveryDate")) || null,
      deliveryTimeWindow: text(prop(row, "deliveryTimeWindow", "DeliveryTimeWindow")) || null,
      deliveryTimeZone: text(prop(row, "deliveryTimeZone", "DeliveryTimeZone")) || null,
      ownerKind: text(prop(row, "ownerKind", "OwnerKind")) || null,
      ownerTenantKey: text(prop(row, "ownerTenantKey", "OwnerTenantKey")) || null,
      ownerSellerPartyId: text(prop(row, "ownerSellerPartyId", "OwnerSellerPartyId")) || null,
      orderLineIds: array(prop(row, "orderLineIds", "OrderLineIds"))
        .map((id) => text(id))
        .filter((id): id is string => Boolean(id)),
      createParcelEligible: Boolean(prop(row, "createParcelEligible", "CreateParcelEligible")),
      createParcelBlockReasonFa: text(prop(row, "createParcelBlockReasonFa", "CreateParcelBlockReasonFa")) || null,
      payableAtCheckoutAmount: number(prop(row, "payableAtCheckoutAmount", "PayableAtCheckoutAmount")),
      carrierCollectAmount: number(prop(row, "carrierCollectAmount", "CarrierCollectAmount")),
      transportMode: text(prop(row, "transportMode", "TransportMode"), "LegacyIncomplete"),
    }];
  });
  const consolidatedPackages = array(prop(item, "consolidatedPackages", "ConsolidatedPackages")).flatMap((raw): AdminConsolidatedPackage[] => {
    const row = record(raw);
    if (!row) return [];
    const consolidatedPackageId = text(prop(row, "consolidatedPackageId", "ConsolidatedPackageId"));
    if (!consolidatedPackageId) return [];
    return [{
      consolidatedPackageId,
      packageNumber: text(prop(row, "packageNumber", "PackageNumber"), "MP"),
      status: text(prop(row, "status", "Status")),
      shippingMethodCode: text(prop(row, "shippingMethodCode", "ShippingMethodCode")),
      shippingMethodLabel: text(prop(row, "shippingMethodLabel", "ShippingMethodLabel"), "—"),
      trackingReference: text(prop(row, "trackingReference", "TrackingReference")) || null,
      note: text(prop(row, "note", "Note")) || null,
      sellerCount: number(prop(row, "sellerCount", "SellerCount")),
      memberShipmentCount: number(prop(row, "memberShipmentCount", "MemberShipmentCount")),
      createdAt: text(prop(row, "createdAt", "CreatedAt")),
      dispatchedAt: text(prop(row, "dispatchedAt", "DispatchedAt")) || null,
      deliveredAt: text(prop(row, "deliveredAt", "DeliveredAt")) || null,
      cancelledAt: text(prop(row, "cancelledAt", "CancelledAt")) || null,
      members: array(prop(row, "members", "Members")).flatMap((memberRaw): AdminConsolidatedPackageMember[] => {
        const member = record(memberRaw);
        if (!member) return [];
        const shipmentId = text(prop(member, "shipmentId", "ShipmentId"));
        if (!shipmentId) return [];
        return [{
          shipmentId,
          sellerPartyId: text(prop(member, "sellerPartyId", "SellerPartyId")),
          fulfillmentId: text(prop(member, "fulfillmentId", "FulfillmentId")),
          joinedAt: text(prop(member, "joinedAt", "JoinedAt")),
          releasedAt: text(prop(member, "releasedAt", "ReleasedAt")) || null,
        }];
      }),
    }];
  });
  const mapped: AdminOrderDetail = {
    checkoutId,
    reference: text(prop(item, "reference", "Reference"), "سفارش"),
    createdAt: text(prop(item, "createdAt", "CreatedAt"), text(prop(item, "submittedAt", "SubmittedAt"))),
    status: text(prop(item, "status", "Status")),
    paymentState: text(prop(item, "paymentState", "PaymentState")),
    lineCount: number(prop(item, "lineCount", "LineCount")),
    sellerCount: number(prop(item, "sellerCount", "SellerCount")),
    subtotal: number(prop(item, "subtotal", "Subtotal")),
    taxAmount: number(prop(item, "taxAmount", "TaxAmount")),
    discountAmount: number(prop(item, "discountAmount", "DiscountAmount")),
    payableAmount: number(prop(item, "payableAmount", "PayableAmount")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    recipientName: text(prop(item, "recipientName", "RecipientName")),
    contactMobile: text(prop(item, "contactMobile", "ContactMobile")),
    provinceName: text(prop(item, "provinceName", "ProvinceName")),
    cityName: text(prop(item, "cityName", "CityName")),
    postalAddress: text(prop(item, "postalAddress", "PostalAddress")),
    postalCode: text(prop(item, "postalCode", "PostalCode")),
    shippingMethodLabel: text(prop(item, "shippingMethodLabel", "ShippingMethodLabel")),
    sellerOrders,
    consolidatedPackages,
    sellerFinancials: array(prop(item, "sellerFinancials", "SellerFinancials")).flatMap((raw): AdminSellerFinancial[] => {
      const row = record(raw);
      if (!row) return [];
      const sellerOrderId = text(prop(row, "sellerOrderId", "SellerOrderId"));
      if (!sellerOrderId) return [];
      return [{
        sellerOrderId,
        sellerPartyId: text(prop(row, "sellerPartyId", "SellerPartyId")),
        sellerDisplayName: text(prop(row, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
        lineCount: number(prop(row, "lineCount", "LineCount")),
        grossAmount: number(prop(row, "grossAmount", "GrossAmount")),
        commissionAmount: number(prop(row, "commissionAmount", "CommissionAmount")),
        payableAmount: number(prop(row, "payableAmount", "PayableAmount")),
        currency: text(prop(row, "currency", "Currency"), "IRR"),
        settlementStatus: text(prop(row, "settlementStatus", "SettlementStatus"), "NotSettled"),
      }];
    }),
    financialEvents: array(prop(item, "financialEvents", "FinancialEvents")).flatMap((raw): AdminFinancialEvent[] => {
      const row = record(raw);
      if (!row) return [];
      return [{
        occurredAt: text(prop(row, "occurredAt", "OccurredAt")),
        eventType: text(prop(row, "eventType", "EventType")),
        amount: number(prop(row, "amount", "Amount")),
        currency: text(prop(row, "currency", "Currency"), "IRR"),
        partyDisplayName: text(prop(row, "partyDisplayName", "PartyDisplayName"), "—"),
        reference: text(prop(row, "reference", "Reference")),
        paymentMethod: text(prop(row, "paymentMethod", "PaymentMethod")),
        status: text(prop(row, "status", "Status")),
        description: text(prop(row, "description", "Description")),
      }];
    }),
    financialSummary: mapAdminFinancialSummary(prop(item, "financialSummary", "FinancialSummary")),
    payment: mapAdminPaymentOps(prop(item, "payment", "Payment")),
    reservationCycle: mapAdminReservationCycleAudit(prop(item, "reservationCycle", "ReservationCycle")),
    shippingGroups,
    operationalDeliveryGroups: array(prop(item, "operationalDeliveryGroups", "OperationalDeliveryGroups")).flatMap(
      (raw): AdminOperationalDeliveryGroup[] => {
        const row = record(raw);
        if (!row) return [];
        const operationalGroupKey = text(prop(row, "operationalGroupKey", "OperationalGroupKey"));
        if (!operationalGroupKey) return [];
        const members = array(prop(row, "members", "Members")).flatMap((memberRaw): AdminOperationalDeliveryMember[] => {
          const member = record(memberRaw);
          if (!member) return [];
          const shippingGroupId = text(prop(member, "shippingGroupId", "ShippingGroupId"));
          const sellerOrderId = text(prop(member, "sellerOrderId", "SellerOrderId"));
          if (!shippingGroupId || !sellerOrderId) return [];
          return [{
            shippingGroupId,
            sellerOrderId,
            sellerPartyId: text(prop(member, "sellerPartyId", "SellerPartyId")),
            sellerDisplayName: text(prop(member, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
            orderLineIds: array(prop(member, "orderLineIds", "OrderLineIds"))
              .map((id) => text(id))
              .filter((id): id is string => Boolean(id)),
            createParcelEligible: Boolean(prop(member, "createParcelEligible", "CreateParcelEligible")),
            createParcelBlockReasonFa:
              text(prop(member, "createParcelBlockReasonFa", "CreateParcelBlockReasonFa")) || null,
            transportMode: text(prop(member, "transportMode", "TransportMode"), "LegacyIncomplete"),
            feeAmount: number(prop(member, "feeAmount", "FeeAmount")),
            currency: text(prop(member, "currency", "Currency"), "IRR"),
            lines: array(prop(member, "lines", "Lines")).flatMap((lineRaw) => {
              const line = record(lineRaw);
              if (!line) return [];
              const orderLineId = text(prop(line, "orderLineId", "OrderLineId"));
              if (!orderLineId) return [];
              return [{
                orderLineId,
                title: text(prop(line, "title", "Title"), "کالای سفارش"),
                remainingPackedQuantity: number(prop(line, "remainingPackedQuantity", "RemainingPackedQuantity")),
                packedQuantity: number(prop(line, "packedQuantity", "PackedQuantity")),
              }];
            }),
          }];
        });
        return [{
          operationalGroupKey,
          methodLabel: text(prop(row, "methodLabel", "MethodLabel"), "—"),
          methodCode: text(prop(row, "methodCode", "MethodCode")),
          serviceCode: text(prop(row, "serviceCode", "ServiceCode")) || null,
          optionCode: text(prop(row, "optionCode", "OptionCode")) || null,
          deliveryDate: text(prop(row, "deliveryDate", "DeliveryDate")) || null,
          deliveryTimeWindow: text(prop(row, "deliveryTimeWindow", "DeliveryTimeWindow")) || null,
          responsibilityLabelFa: text(prop(row, "responsibilityLabelFa", "ResponsibilityLabelFa")) || null,
          isCrossSellerMarketplace: Boolean(prop(row, "isCrossSellerMarketplace", "IsCrossSellerMarketplace")),
          separateReasonFa: text(prop(row, "separateReasonFa", "SeparateReasonFa")) || null,
          consolidateEligible: Boolean(prop(row, "consolidateEligible", "ConsolidateEligible")),
          consolidateBlockReasonFa:
            text(prop(row, "consolidateBlockReasonFa", "ConsolidateBlockReasonFa")) || null,
          combinedFeeTotal: number(prop(row, "combinedFeeTotal", "CombinedFeeTotal")),
          currency: text(prop(row, "currency", "Currency"), "IRR"),
          members,
          feeBreakdown: array(prop(row, "feeBreakdown", "FeeBreakdown")).flatMap(
            (feeRaw): AdminOperationalFeeBreakdown[] => {
              const fee = record(feeRaw);
              if (!fee) return [];
              const shippingGroupId = text(prop(fee, "shippingGroupId", "ShippingGroupId"));
              if (!shippingGroupId) return [];
              return [{
                shippingGroupId,
                sellerDisplayName: text(prop(fee, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
                feeAmount: number(prop(fee, "feeAmount", "FeeAmount")),
                currency: text(prop(fee, "currency", "Currency"), "IRR"),
              }];
            },
          ),
          actorMayManageOperations: (() => {
            const raw = prop(row, "actorMayManageOperations", "ActorMayManageOperations");
            return raw === undefined || raw === null ? true : Boolean(raw);
          })(),
          plannedDispatch: (() => {
            const dispatch = record(prop(row, "plannedDispatch", "PlannedDispatch"));
            if (!dispatch) return null;
            const handoffDate = text(prop(dispatch, "handoffDate", "HandoffDate")) || null;
            if (!handoffDate) return null;
            return {
              handoffDate,
              handoffTimeWindow: text(prop(dispatch, "handoffTimeWindow", "HandoffTimeWindow")) || "—",
              handoffTimeZone: text(prop(dispatch, "handoffTimeZone", "HandoffTimeZone")) || null,
              transportWorkingDays: number(prop(dispatch, "transportWorkingDays", "TransportWorkingDays")),
              policyVersion: number(prop(dispatch, "policyVersion", "PolicyVersion")),
              distinctVariants: number(prop(dispatch, "distinctVariants", "DistinctVariants")),
              preparationStartUtc: text(prop(dispatch, "preparationStartUtc", "PreparationStartUtc")) || null,
              transferDepartureUtc: text(prop(dispatch, "transferDepartureUtc", "TransferDepartureUtc")) || null,
              handoffDeadlineUtc: text(prop(dispatch, "handoffDeadlineUtc", "HandoffDeadlineUtc")) || null,
              preparationMinutes: optionalNumber(prop(dispatch, "preparationMinutes", "PreparationMinutes")),
              handoffMinutes: optionalNumber(prop(dispatch, "handoffMinutes", "HandoffMinutes")),
            };
          })(),
        }];
      },
    ),
  };
  return enrichAdminOrderDetail(mapped, culture);
}

function mapAdminFinancialSummary(value: unknown): AdminFinancialSummary {
  const item = record(value);
  if (!item) {
    return {
      totalSellerShare: 0,
      totalCommission: 0,
      grossOrderProfit: 0,
      payableToSellers: 0,
      customerGrossAmount: 0,
      shippingCost: 0,
      customerDiscounts: 0,
      totalReceivedFromCustomer: 0,
      currency: "IRR",
    };
  }
  return {
    totalSellerShare: number(prop(item, "totalSellerShare", "TotalSellerShare")),
    totalCommission: number(prop(item, "totalCommission", "TotalCommission")),
    grossOrderProfit: number(prop(item, "grossOrderProfit", "GrossOrderProfit")),
    payableToSellers: number(prop(item, "payableToSellers", "PayableToSellers")),
    customerGrossAmount: number(prop(item, "customerGrossAmount", "CustomerGrossAmount")),
    shippingCost: number(prop(item, "shippingCost", "ShippingCost")),
    customerDiscounts: number(prop(item, "customerDiscounts", "CustomerDiscounts")),
    totalReceivedFromCustomer: number(prop(item, "totalReceivedFromCustomer", "TotalReceivedFromCustomer")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
  };
}


function mapAdminPaymentOps(value: unknown): AdminPaymentOps | null {
  const item = record(value);
  if (!item) return null;
  const paymentId = text(prop(item, "paymentId", "PaymentId"));
  if (!paymentId) return null;
  return {
    paymentId,
    checkoutId: text(prop(item, "checkoutId", "CheckoutId")),
    status: text(prop(item, "status", "Status")),
    amount: number(prop(item, "amount", "Amount")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    providerCode: text(prop(item, "providerCode", "ProviderCode")),
    providerRequestReference: text(prop(item, "providerRequestReference", "ProviderRequestReference")) || null,
    providerTransactionReference: text(prop(item, "providerTransactionReference", "ProviderTransactionReference")) || null,
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    updatedAt: text(prop(item, "updatedAt", "UpdatedAt")),
    completedAt: text(prop(item, "completedAt", "CompletedAt")) || null,
    lastFailureCode: text(prop(item, "lastFailureCode", "LastFailureCode")) || null,
    reconcileEligible: Boolean(prop(item, "reconcileEligible", "ReconcileEligible")),
    customerTransferReference: text(prop(item, "customerTransferReference", "CustomerTransferReference")) || null,
    proofMediaAssetId: text(prop(item, "proofMediaAssetId", "ProofMediaAssetId")) || null,
    evidenceSubmittedAt: text(prop(item, "evidenceSubmittedAt", "EvidenceSubmittedAt")) || null,
    ...mapReservationSummaryFields(item),
  };
}

function mapReservationSummaryFields(item: Record<string, unknown>): AdminReservationCycleSummary {
  const fallback = emptyReservationSummary();
  const cycleRaw = prop(item, "reservationCycleNumber", "ReservationCycleNumber");
  const cycleNumber = cycleRaw === null || cycleRaw === undefined || cycleRaw === ""
    ? null
    : number(cycleRaw);
  return {
    reservationLabel: text(prop(item, "reservationLabel", "ReservationLabel"), fallback.reservationLabel),
    reservationLabelEn: text(prop(item, "reservationLabelEn", "ReservationLabelEn"), fallback.reservationLabelEn),
    reservationState: text(prop(item, "reservationState", "ReservationState"), fallback.reservationState),
    reservationCycleNumber: cycleNumber === 0 && (cycleRaw === null || cycleRaw === undefined) ? null : cycleNumber || null,
    reservationRetryPossible: Boolean(prop(item, "reservationRetryPossible", "ReservationRetryPossible")),
    reservationNeedsReacquire: Boolean(prop(item, "reservationNeedsReacquire", "ReservationNeedsReacquire")),
    reservationRetryLimitReached: Boolean(prop(item, "reservationRetryLimitReached", "ReservationRetryLimitReached")),
  };
}

export function mapAdminReservationCycleAudit(value: unknown): AdminReservationCycleAudit | null {
  const item = record(value);
  if (!item) return null;
  const statusFa = text(prop(item, "statusLabelFa", "StatusLabelFa"));
  if (!statusFa) return null;
  return {
    statusLabelFa: statusFa,
    statusLabelEn: text(prop(item, "statusLabelEn", "StatusLabelEn")),
    reasonLabelFa: text(prop(item, "reasonLabelFa", "ReasonLabelFa"), "—"),
    reasonLabelEn: text(prop(item, "reasonLabelEn", "ReasonLabelEn"), "—"),
    currentCycleNumber: optionalNumber(prop(item, "currentCycleNumber", "CurrentCycleNumber")),
    totalCyclesUsed: number(prop(item, "totalCyclesUsed", "TotalCyclesUsed")),
    maxCycles: number(prop(item, "maxCycles", "MaxCycles")),
    retryCountRemaining: number(prop(item, "retryCountRemaining", "RetryCountRemaining")),
    startedAt: text(prop(item, "startedAt", "StartedAt")) || null,
    expiresAt: text(prop(item, "expiresAt", "ExpiresAt")) || null,
    serverTime: text(prop(item, "serverTime", "ServerTime")),
    secondsRemaining: number(prop(item, "secondsRemaining", "SecondsRemaining")),
    supplyStatus: text(prop(item, "supplyStatus", "SupplyStatus"), "NotApplicable"),
    supplyStatusLabelFa: text(prop(item, "supplyStatusLabelFa", "SupplyStatusLabelFa")),
    retryLimitReached: Boolean(prop(item, "retryLimitReached", "RetryLimitReached")),
    canRetryReservation: Boolean(prop(item, "canRetryReservation", "CanRetryReservation")),
    canExtendTimer: Boolean(prop(item, "canExtendTimer", "CanExtendTimer")),
    history: array(prop(item, "history", "History")).flatMap((raw): AdminReservationCycleHistoryRow[] => {
      const row = record(raw);
      if (!row) return [];
      return [{
        cycleNumber: number(prop(row, "cycleNumber", "CycleNumber")),
        statusLabelFa: text(prop(row, "statusLabelFa", "StatusLabelFa")),
        statusLabelEn: text(prop(row, "statusLabelEn", "StatusLabelEn")),
        reasonLabelFa: text(prop(row, "reasonLabelFa", "ReasonLabelFa"), "—"),
        reasonLabelEn: text(prop(row, "reasonLabelEn", "ReasonLabelEn"), "—"),
        startedAt: text(prop(row, "startedAt", "StartedAt")),
        expiresAt: text(prop(row, "expiresAt", "ExpiresAt")),
        endedAt: text(prop(row, "endedAt", "EndedAt")) || null,
        effectiveHoldMinutes: number(prop(row, "effectiveHoldMinutes", "EffectiveHoldMinutes")),
        effectiveMaxCycles: number(prop(row, "effectiveMaxCycles", "EffectiveMaxCycles")),
        policySource: text(prop(row, "policySource", "PolicySource")),
        policySourceLabelFa: text(prop(row, "policySourceLabelFa", "PolicySourceLabelFa")),
        policySourceLabelEn: text(prop(row, "policySourceLabelEn", "PolicySourceLabelEn")),
        paymentAttemptRef: text(prop(row, "paymentAttemptRef", "PaymentAttemptRef")) || null,
      }];
    }),
    events: array(prop(item, "events", "Events")).flatMap((raw): AdminReservationCycleEventView[] => {
      const row = record(raw);
      if (!row) return [];
      return [{
        kindLabelFa: text(prop(row, "kindLabelFa", "KindLabelFa")),
        kindLabelEn: text(prop(row, "kindLabelEn", "KindLabelEn")),
        occurredAt: text(prop(row, "occurredAt", "OccurredAt")),
        cycleNumber: optionalNumber(prop(row, "cycleNumber", "CycleNumber")),
        detailFa: text(prop(row, "detailFa", "DetailFa")),
        detailEn: text(prop(row, "detailEn", "DetailEn")),
      }];
    }),
    shortages: array(prop(item, "shortages", "Shortages")).flatMap((raw): AdminReservationShortageLine[] => {
      const row = record(raw);
      if (!row) return [];
      return [{
        itemTitle: text(prop(row, "itemTitle", "ItemTitle"), "قلم"),
        required: number(prop(row, "required", "Required")),
        available: number(prop(row, "available", "Available")),
        shortage: number(prop(row, "shortage", "Shortage")),
        unitCode: text(prop(row, "unitCode", "UnitCode")) || null,
      }];
    }),
  };
}

function optionalNumber(value: unknown): number | null {
  if (value === null || value === undefined || value === "") return null;
  const n = number(value);
  return Number.isFinite(n) ? n : null;
}




function actorId(): string {
  if (typeof window === "undefined") return DEFAULT_ADMIN_ACTOR_ID;
  return window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? DEFAULT_ADMIN_ACTOR_ID;
}

export { prepareAdminDevActor } from "../../lib/admin/admin-dev-actor.ts";

async function read(path: string): Promise<AdminResult<unknown>> {
  try {
    const response = await fetch(path, { headers: adminHeaders() });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      // کد پایدار سرور حفظ می‌شود؛ ساختن «admin.http.400» قرارداد typed سرور را دور می‌ریخت و
      // کد ماشینی خام به اپراتور می‌رسید. نگاشت به متن فقط در لایهٔ نمایش انجام می‌شود.
      const code = parseAdminProblemErrorCode(payload, response.status);
      return { state: "error", data: null, status: response.status, message: code, code };
    }
    return { state: "ok", data: payload, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable", code: null };
  }
}

async function mapped<T>(path: string, mapper: (value: unknown) => T | null): Promise<AdminResult<T>> {
  const response = await read(path);
  if (response.state !== "ok") return { ...response, data: null };
  const data = mapper(response.data);
  return data == null ? { state: "error", data: null, status: response.status, message: "admin.invalid-response" } : { ...response, data };
}


/** فهرست سفارش‌های همهٔ فروشندگان را از Host می‌خواند. */
export function loadAdminOrders(culture?: string): Promise<AdminResult<AdminOrderRow[]>> {
  return mapped("/v1/admin/orders", (value) => Array.isArray(value) ? value.map((row) => mapAdminOrder(row, culture)).filter((row): row is AdminOrderRow => row !== null) : null);
}

/** جزئیات checkout را از مرز مجاز Admin می‌خواند. */
export function loadAdminOrderDetail(checkoutId: string, culture?: string): Promise<AdminResult<AdminOrderDetail>> {
  return mapped(`/v1/admin/orders/${encodeURIComponent(checkoutId)}`, (value) => mapAdminOrderDetail(value, culture));
}





export type AdminOrderSupplyStatus = {
  checkoutId: string;
  status: string;
  lines: Array<{
    itemTitle: string | null;
    unitCode: string | null;
    required: number;
    available: number;
    shortage: number;
    lineStatus: string;
  }>;
};

/** تصویر CheckOnly تأمین سفارش — یک درخواست برای جزئیات. */
export async function loadAdminOrderSupply(checkoutId: string): Promise<AdminResult<AdminOrderSupplyStatus>> {
  try {
    const response = await fetch(`/v1/admin/orders/${encodeURIComponent(checkoutId)}/supply-status`, {
      headers: adminHeaders(),
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: "admin.invalid-response" };
    }
    const item = record(await response.json().catch(() => null));
    const id = text(prop(item ?? {}, "checkoutId", "CheckoutId"));
    if (!item || !id) {
      return { state: "error", data: null, status: response.status, message: "admin.invalid-response" };
    }
    const rawLines = prop(item, "lines", "Lines");
    return {
      state: "ok",
      status: response.status,
      data: {
        checkoutId: id,
        status: text(prop(item, "status", "Status"), "NotApplicable"),
        lines: Array.isArray(rawLines)
          ? rawLines.flatMap((line) => {
              const row = record(line);
              if (!row) return [];
              return [{
                itemTitle: text(prop(row, "itemTitle", "ItemTitle")) || null,
                unitCode: text(prop(row, "unitCode", "UnitCode")) || null,
                required: number(prop(row, "required", "Required")),
                available: number(prop(row, "available", "Available")),
                shortage: number(prop(row, "shortage", "Shortage")),
                lineStatus: text(prop(row, "lineStatus", "LineStatus"), "NotApplicable"),
              }];
            })
          : [],
      },
    };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Server GridQuery — سفارش‌های Admin. */
export function queryAdminOrdersGrid(query: GridServerQuery, culture?: string): Promise<AdminGridQueryResult<AdminOrderRow>> {
  return postAdminGridQuery("/v1/admin/orders/query", query, adminHeaders(), (item) => mapAdminOrder(item, culture));
}





/** هدر Admin را برای کلاینت قدیمی Product Workspace فراهم می‌کند. */
export function adminHeaders(extra?: Record<string, string>): Record<string, string> {
  return { ...adminRequestHeaders(), [ADMIN_DEV_ACTOR_HEADER]: actorId(), ...(extra ?? {}) };
}
