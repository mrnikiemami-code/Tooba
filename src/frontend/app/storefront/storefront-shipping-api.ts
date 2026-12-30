import type { Locale } from "../../lib/i18n/locale.ts";
import { getShippingPromotionInput, loadStorefrontPromotionCheckoutContext } from "./storefront-promotion-checkout-context.ts";
import { parseGroupLineMethods } from "./storefront-shipping-line-method-contract.ts";
import { cartHeaders, persistCommittedCheckoutAndDetachActiveCart, readCartSession, StorefrontCartApiError, toCustomerCartMessage } from "./storefront-cart-api.ts";
import { customerAuthHeaders } from "../customer-panel/customer-api.ts";
import { readStoredCouponCode, toCustomerCheckoutMessage } from "./storefront-checkout-api.ts";
import type { StorefrontCheckoutPage } from "./storefront-checkout-api.ts";
import { type Locale } from "../../lib/i18n/locale.ts";
import { isDisplayableServerDetail } from "../../lib/i18n/displayable-server-detail.ts";

const SHIPPING_IDEMPOTENCY_KEY = "tooba.storefront.shippingCommitIdempotency";
const CHECKOUT_ID_KEY = "tooba.storefront.checkoutId";

import type { StorefrontShippingMethod, StorefrontDeliveryDateOption, StorefrontDeliveryTimeOption, StorefrontShippingGroupView, StorefrontShippingDraft, StorefrontShippingGroupHorizonView, StorefrontShippingUnavailableMethod, StorefrontShippingProjection, StorefrontCapturedDateSlot, CapturedSlotsStatus, StorefrontCapturedSlot, StorefrontCapturedPreviewMethod, StorefrontCapturedPreviewGroup, StorefrontCapturedPreview, StorefrontShippingSelectionInput } from "./storefront-shipping-types.ts";
export type { StorefrontShippingMethod, StorefrontDeliveryDateOption, StorefrontDeliveryTimeOption, StorefrontProvinceOption, StorefrontShippingGroupView, StorefrontShippingDraft, StorefrontCapturedGroupSelectionInput, StorefrontShippingGroupSelectionInput, StorefrontShippingGroupHorizonView, StorefrontShippingUnavailableMethod, StorefrontShippingProjection, StorefrontCapturedDateSlot, CapturedSlotsStatus, StorefrontCapturedSlot, StorefrontCapturedPreviewMethod, StorefrontCapturedPreviewGroup, StorefrontCapturedPreview, StorefrontShippingSelectionInput } from "./storefront-shipping-types.ts";

function asRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

function prop(record: Record<string, unknown>, ...names: string[]): unknown {
  for (const name of names) {
    if (Object.prototype.hasOwnProperty.call(record, name) && record[name] !== undefined) {
      return record[name];
    }
  }
  return undefined;
}

function asString(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

function asNumber(value: unknown, fallback = 0): number {
  if (typeof value === "number" && Number.isFinite(value)) return value;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : fallback;
}

/** TB-229: مبلغ nullable؛ نبود مقدار «صفر» نیست. (رمزگشای legacy؛ مسیر capture‌شده متن دقیق دارد.) */
function asNullableNumber(value: unknown): number | null {
  if (value == null || value === "") return null;
  if (typeof value === "number") return Number.isFinite(value) ? value : null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

function asBool(value: unknown): boolean {
  return value === true;
}

/** (135) فهرست شناسهٔ خطوط؛ مقدار نامعتبر ⇒ null (سرور قدیمی/پاسخ ناقص) بدون حدس. */
function asStringArray(value: unknown): string[] | null {
  if (!Array.isArray(value)) return null;
  return value.filter((item): item is string => typeof item === "string" && item.length > 0);
}

async function throwShippingError(response: Response): Promise<never> {
  const payload: unknown = await response.json().catch(() => null);
  const body = asRecord(payload);
  throw new StorefrontCartApiError(
    response.status,
    body ? asString(prop(body, "errorCode", "ErrorCode")) || null : null,
    body ? asString(prop(body, "detail", "Detail") ?? prop(body, "title", "Title"), "خطای ارسال") : "خطای ارسال",
    {
      currentCount: asNumber(prop(body ?? {}, "currentCount", "CurrentCount"), Number.NaN),
      maxCount: asNumber(prop(body ?? {}, "maxCount", "MaxCount"), Number.NaN),
      nextAvailableAt: asString(prop(body ?? {}, "nextAvailableAt", "NextAvailableAt")) || null,
    },
  );
}

function mapMethod(value: unknown): StorefrontShippingMethod | null {
  const item = asRecord(value);
  if (!item) return null;
  const methodCode = asString(prop(item, "methodCode", "MethodCode"));
  if (!methodCode) return null;
  return {
    methodCode,
    label: asString(prop(item, "label", "Label")),
    serviceCode: asString(prop(item, "serviceCode", "ServiceCode")),
    iconKey: asString(prop(item, "iconKey", "IconKey"), "truck"),
    priceAmount: asNumber(prop(item, "priceAmount", "PriceAmount")),
    leadDays: asNumber(prop(item, "leadDays", "LeadDays")),
    isFree: asBool(prop(item, "isFree", "IsFree")),
    estimationLabel: asString(prop(item, "estimationLabel", "EstimationLabel")),
  };
}

function mapGroup(value: unknown): StorefrontShippingGroupView | null {
  const item = asRecord(value);
  if (!item) return null;
  const shippingGroupId = asString(prop(item, "shippingGroupId", "ShippingGroupId"));
  const methodCode = asString(prop(item, "methodCode", "MethodCode"));
  if (!shippingGroupId || !methodCode) return null;
  return {
    shippingGroupId,
    sellerPartyId: asString(prop(item, "sellerPartyId", "SellerPartyId")),
    methodCode,
    serviceCode: asString(prop(item, "serviceCode", "ServiceCode")) || null,
    optionCode: asString(prop(item, "optionCode", "OptionCode")) || null,
    methodLabel: asString(prop(item, "methodLabel", "MethodLabel")),
    shippingAmount: asNumber(prop(item, "shippingAmount", "ShippingAmount")),
    currency: asString(prop(item, "currency", "Currency"), "IRR"),
    minimumDeliveryDate: asString(prop(item, "minimumDeliveryDate", "MinimumDeliveryDate")),
    selectedDeliveryDate: asString(prop(item, "selectedDeliveryDate", "SelectedDeliveryDate")) || null,
    selectedDeliveryTimeWindow:
      asString(prop(item, "selectedDeliveryTimeWindow", "SelectedDeliveryTimeWindow")) || null,
    leadDays: asNumber(prop(item, "leadDays", "LeadDays")),
    lineCount: asNumber(prop(item, "lineCount", "LineCount")),
    cartLineIds: asStringArray(prop(item, "cartLineIds", "CartLineIds")),
    orderLineIds: asStringArray(prop(item, "orderLineIds", "OrderLineIds")),
  };
}

function mapDraft(value: unknown): StorefrontShippingDraft | null {
  const item = asRecord(value);
  if (!item) return null;
  const cartId = asString(prop(item, "cartId", "CartId"));
  if (!cartId) return null;
  const groupsRaw = prop(item, "shippingGroups", "ShippingGroups");
  return {
    cartId,
    cartVersion: asNumber(prop(item, "cartVersion", "CartVersion")),
    firstName: asString(prop(item, "firstName", "FirstName")),
    lastName: asString(prop(item, "lastName", "LastName")),
    recipientName: asString(prop(item, "recipientName", "RecipientName")),
    contactMobile: asString(prop(item, "contactMobile", "ContactMobile")),
    provinceName: asString(prop(item, "provinceName", "ProvinceName")),
    cityName: asString(prop(item, "cityName", "CityName")),
    postalAddress: asString(prop(item, "postalAddress", "PostalAddress")),
    postalCode: asString(prop(item, "postalCode", "PostalCode")),
    savedAddressId: asString(prop(item, "savedAddressId", "SavedAddressId")) || null,
    shippingMethodCode: asString(prop(item, "shippingMethodCode", "ShippingMethodCode")),
    shippingMethodLabel: asString(prop(item, "shippingMethodLabel", "ShippingMethodLabel")),
    shippingAmount: asNumber(prop(item, "shippingAmount", "ShippingAmount")),
    minimumDeliveryDate: asString(prop(item, "minimumDeliveryDate", "MinimumDeliveryDate")),
    selectedDeliveryDate: asString(prop(item, "selectedDeliveryDate", "SelectedDeliveryDate")) || null,
    selectedDeliveryTimeWindow: asString(prop(item, "selectedDeliveryTimeWindow", "SelectedDeliveryTimeWindow")) || null,
    customerNote: asString(prop(item, "customerNote", "CustomerNote")) || null,
    shippingGroups: Array.isArray(groupsRaw)
      ? groupsRaw.map(mapGroup).filter((g): g is StorefrontShippingGroupView => g !== null)
      : [],
    /**
     * TB-237: نسخهٔ انتخابِ **ذخیره‌شده** به‌صورت متن دقیق؛ همان مقداری که CAS بعدی باید بفرستد.
     * نبود یعنی صفر/هیچ انتخاب capture‌شده‌ای ثبت نشده است.
     */
    selectionRevision: asExactTokenOrNull(prop(item, "selectionRevision", "SelectionRevision")),
  };
}

function mapDateOption(row: unknown): StorefrontDeliveryDateOption {
  const r = asRecord(row) ?? {};
  return {
    value: asString(prop(r, "value", "Value")),
    label: asString(prop(r, "label", "Label")),
    subLabel: asString(prop(r, "subLabel", "SubLabel")),
    isEarliest: asBool(prop(r, "isEarliest", "IsEarliest")),
  };
}

function mapTimeOption(row: unknown): StorefrontDeliveryTimeOption {
  const r = asRecord(row) ?? {};
  return {
    value: asString(prop(r, "value", "Value")),
    label: asString(prop(r, "label", "Label")),
  };
}

function asArray(value: unknown): unknown[] {
  return Array.isArray(value) ? value : [];
}

/** TB-150: افق مستقل یک گروه؛ ردیف بدون کلید پایدار/روش نادیده گرفته می‌شود (بدون حدس). */
function mapGroupHorizon(value: unknown): StorefrontShippingGroupHorizonView | null {
  const item = asRecord(value);
  if (!item) return null;
  const groupKey = asString(prop(item, "groupKey", "GroupKey"));
  const methodCode = asString(prop(item, "methodCode", "MethodCode"));
  if (!groupKey || !methodCode) return null;
  return {
    groupKey,
    shippingGroupId: asString(prop(item, "shippingGroupId", "ShippingGroupId")) || null,
    sellerPartyId: asString(prop(item, "sellerPartyId", "SellerPartyId")),
    methodCode,
    minimumDeliveryDate: asString(prop(item, "minimumDeliveryDate", "MinimumDeliveryDate")),
    eligibleDates: asArray(prop(item, "eligibleDates", "EligibleDates")).map(mapDateOption),
    eligibleTimeWindows: asArray(prop(item, "eligibleTimeWindows", "EligibleTimeWindows")).map(mapTimeOption),
    selectedDeliveryDate: asString(prop(item, "selectedDeliveryDate", "SelectedDeliveryDate")) || null,
    selectedDeliveryTimeWindow:
      asString(prop(item, "selectedDeliveryTimeWindow", "SelectedDeliveryTimeWindow")) || null,
    leadDays: asNumber(prop(item, "leadDays", "LeadDays")),
    sellerPreparationDays: asNumber(prop(item, "sellerPreparationDays", "SellerPreparationDays")),
  };
}

export function mapShippingProjection(value: unknown): StorefrontShippingProjection {
  const item = asRecord(value);
  if (!item) {
    throw new StorefrontCartApiError(500, "پاسخ ارسال نامعتبر است.");
  }
  const methodsRaw = prop(item, "methods", "Methods");
  const unavailableRaw = prop(item, "unavailableMethods", "UnavailableMethods");
  const datesRaw = prop(item, "deliveryDates", "DeliveryDates");
  const timesRaw = prop(item, "deliveryTimeWindows", "DeliveryTimeWindows");
  const provincesRaw = prop(item, "provinces", "Provinces");
  const horizonsRaw = prop(item, "shippingGroupHorizons", "ShippingGroupHorizons");
  const lineMethodsRaw = prop(item, "groupLineMethods", "GroupLineMethods");
  const groupLineMethods = lineMethodsRaw == null ? null : parseGroupLineMethods(lineMethodsRaw, mapMethod);
  return {
    cartId: asString(prop(item, "cartId", "CartId")),
    cartVersion: asNumber(prop(item, "cartVersion", "CartVersion")),
    currency: asString(prop(item, "currency", "Currency"), "IRR"),
    itemCount: asNumber(prop(item, "itemCount", "ItemCount")),
    subtotalExclusiveOfTax: asNumber(prop(item, "subtotalExclusiveOfTax", "SubtotalExclusiveOfTax")),
    sellerCount: asNumber(prop(item, "sellerCount", "SellerCount")),
    maxSellerPreparationDays: asNumber(prop(item, "maxSellerPreparationDays", "MaxSellerPreparationDays")),
    methods: Array.isArray(methodsRaw)
      ? methodsRaw.map(mapMethod).filter((m): m is StorefrontShippingMethod => m !== null)
      : [],
    ...(groupLineMethods === null ? {} : { groupLineMethods }),
    selectedMethodCode: asString(prop(item, "selectedMethodCode", "SelectedMethodCode")) || null,
    selectedShippingAmount: asNumber(prop(item, "selectedShippingAmount", "SelectedShippingAmount")),
    minimumDeliveryDate: asString(prop(item, "minimumDeliveryDate", "MinimumDeliveryDate")) || null,
    deliveryDates: asArray(datesRaw).map(mapDateOption),
    deliveryTimeWindows: asArray(timesRaw).map(mapTimeOption),
    draft: mapDraft(prop(item, "draft", "Draft")),
    revalidationMessage: asString(prop(item, "revalidationMessage", "RevalidationMessage")) || null,
    provinces: Array.isArray(provincesRaw)
      ? provincesRaw.map((row) => {
          const r = asRecord(row) ?? {};
          const cities = prop(r, "cities", "Cities");
          return {
            code: asString(prop(r, "code", "Code")),
            label: asString(prop(r, "label", "Label")),
            cities: Array.isArray(cities) ? cities.map((c) => String(c)) : [],
          };
        })
      : [],
    shippingGroupHorizons: asArray(horizonsRaw)
      .map(mapGroupHorizon)
      .filter((h): h is StorefrontShippingGroupHorizonView => h !== null),
    unavailableMethods: Array.isArray(unavailableRaw)
      ? unavailableRaw
          .map((row) => {
            const r = asRecord(row) ?? {};
            const methodCode = asString(prop(r, "methodCode", "MethodCode"));
            if (!methodCode) return null;
            return {
              methodCode,
              reasonCode: asString(prop(r, "reasonCode", "ReasonCode")),
            };
          })
          .filter((m): m is StorefrontShippingUnavailableMethod => m !== null)
      : null,
    capturedPreview: mapCapturedPreview(prop(item, "capturedPreview", "CapturedPreview")),
  };
}

/**
 * TB-229-R1: پیش‌نمایش خواندنی گروه‌های capture‌شده — رمزگشای **سخت‌گیر**.
 *
 * قواعد:
 * - غایب/`null` ⇒ `null` (کلید خاموش؛ رفتار قبلی دست‌نخورده).
 * - حاضر ولی نامعتبر ⇒ `{ state: "untrusted" }`؛ هیچ گروهی ساخته نمی‌شود، هیچ ردیفی بی‌صدا حذف
 *   نمی‌شود و مسیر قدیمی هم جای آن نمی‌نشیند.
 * - مبالغ فقط **متن اعشاری دقیق** پذیرفته می‌شوند؛ هیچ `Number`/`parseFloat`/گردکردن روی پول نیست و
 *   مقدار نامعتبر هرگز به ۰ یا مبلغ دیگر تبدیل نمی‌شود.
 */
function mapCapturedPreview(value: unknown): StorefrontCapturedPreview | null {
  if (value === undefined || value === null) return null;
  const raw = asRecord(value);
  if (!raw) return untrustedPreview();

  const enabled = prop(raw, "enabled", "Enabled");
  if (enabled === false) {
    return {
      state: "ok",
      enabled: false,
      currency: null,
      groups: [],
      unavailableReason: null,
      selectionRevision: null,
      selectionEnabled: false,
      checkoutEnabled: false,
    };
  }
  if (enabled !== true) return untrustedPreview();

  const currency = asNonEmptyString(prop(raw, "currency", "Currency"));
  if (!currency) return untrustedPreview();

  const groupsRaw = prop(raw, "groups", "Groups");
  if (!Array.isArray(groupsRaw)) return untrustedPreview();

  const groups: StorefrontCapturedPreviewGroup[] = [];
  const seenGroupKeys = new Set<string>();
  for (const row of groupsRaw) {
    const g = asRecord(row);
    if (!g) return untrustedPreview();
    const groupKey = asNonEmptyString(prop(g, "groupKey", "GroupKey"));
    if (!groupKey || seenGroupKeys.has(groupKey)) return untrustedPreview();
    seenGroupKeys.add(groupKey);

    const sellerPartyId = asNonEmptyString(prop(g, "sellerPartyId", "SellerPartyId"));
    if (!sellerPartyId) return untrustedPreview();

    const rawLineIds = prop(g, "cartLineIds", "CartLineIds");
    if (!Array.isArray(rawLineIds) || rawLineIds.length === 0) return untrustedPreview();
    const cartLineIds: string[] = [];
    for (const lineId of rawLineIds) {
      const text = asNonEmptyString(lineId);
      if (!text || cartLineIds.includes(text)) return untrustedPreview();
      cartLineIds.push(text);
    }

    const goodsText = decodeExactAmount(prop(g, "finalGoodsAmountAfterDiscountAndTax", "FinalGoodsAmountAfterDiscountAndTax"));
    if (goodsText === INVALID) return untrustedPreview();

    const methodsRaw = prop(g, "methods", "Methods");
    if (!Array.isArray(methodsRaw)) return untrustedPreview();
    const methods: StorefrontCapturedPreviewMethod[] = [];
    const seenMethods = new Set<string>();
    for (const m of methodsRaw) {
      const method = asRecord(m);
      if (!method) return untrustedPreview();
      const serviceCode = asNonEmptyString(prop(method, "serviceCode", "ServiceCode"));
      if (!serviceCode) return untrustedPreview();
      const optionCode = asNonEmptyString(prop(method, "optionCode", "OptionCode"));
      const methodKey = `${serviceCode}\u001f${optionCode ?? ""}`.toLowerCase();
      if (seenMethods.has(methodKey)) return untrustedPreview();
      seenMethods.add(methodKey);

      const methodLabel = asNonEmptyString(prop(method, "methodLabel", "MethodLabel"));
      if (!methodLabel) return untrustedPreview();

      const methodCurrency = asNonEmptyString(prop(method, "currency", "Currency"));
      if (!methodCurrency || methodCurrency !== currency) return untrustedPreview();

      const freight = decodeExactAmount(prop(method, "freightAmount", "FreightAmount"));
      const packaging = decodeExactAmount(prop(method, "packagingAmount", "PackagingAmount"));
      const payable = decodeExactAmount(prop(method, "payableAtCheckoutAmount", "PayableAtCheckoutAmount"));
      const carrier = decodeExactAmount(prop(method, "carrierCollectAmount", "CarrierCollectAmount"));
      if (freight === INVALID || packaging === INVALID || payable === INVALID || carrier === INVALID) {
        return untrustedPreview();
      }

      const datesRaw = prop(method, "availableDates", "AvailableDates");
      if (!Array.isArray(datesRaw)) return untrustedPreview();
      const availableDates: StorefrontCapturedDateSlot[] = [];
      for (const d of datesRaw) {
        const slot = asRecord(d);
        if (!slot) return untrustedPreview();
        const date = asNonEmptyString(prop(slot, "date", "Date"));
        if (!date || !ISO_DATE.test(date) || availableDates.some((existing) => existing.value === date)) {
          return untrustedPreview();
        }
        const decodedSlots = decodeCapturedSlots(prop(slot, "slots", "Slots"));
        availableDates.push({
          value: date,
          label: asString(prop(slot, "label", "Label")),
          subLabel: asString(prop(slot, "subLabel", "SubLabel")),
          intervalText: asNonEmptyString(prop(slot, "intervalText", "IntervalText")),
          isEarliest: prop(slot, "isEarliest", "IsEarliest") === true,
          slots: decodedSlots.slots,
          slotsStatus: decodedSlots.status,
        });
      }

      methods.push({
        methodLabel,
        serviceCode,
        optionCode,
        freightAmountText: freight,
        packagingAmountText: packaging,
        payableAtCheckoutAmountText: payable,
        carrierCollectAmountText: carrier,
        currency: methodCurrency,
        earliestEligibleDate: asIsoDateOrNull(prop(method, "earliestEligibleDate", "EarliestEligibleDate")),
        availableDates,
        unavailableReason: asNonEmptyString(prop(method, "unavailableReason", "UnavailableReason")),
        confirmationSnapshotId: asExactTokenOrNull(prop(method, "confirmationSnapshotId", "ConfirmationSnapshotId")),
        confirmationSourceRevision: asExactTokenOrNull(prop(method, "confirmationSourceRevision", "ConfirmationSourceRevision")),
        confirmationSelectionVersion: asExactTokenOrNull(prop(method, "confirmationSelectionVersion", "ConfirmationSelectionVersion")),
        confirmationAreaGroupId: asExactTokenOrNull(prop(method, "confirmationAreaGroupId", "ConfirmationAreaGroupId")),
        confirmationRateRowId: asExactTokenOrNull(prop(method, "confirmationRateRowId", "ConfirmationRateRowId")),
      });
    }

    groups.push({
      groupKey,
      typeLabel: asNonEmptyString(prop(g, "typeLabel", "TypeLabel")),
      sellerPartyId,
      cartLineIds,
      finalGoodsAmountText: goodsText,
      methods,
      unavailableReason: asNonEmptyString(prop(g, "unavailableReason", "UnavailableReason")),
    });
  }

  return {
    state: "ok",
    enabled: true,
    currency,
    groups,
    unavailableReason: asNonEmptyString(prop(raw, "noticeReason", "NoticeReason")),
    selectionRevision: asExactTokenOrNull(prop(raw, "selectionRevision", "SelectionRevision")),
    selectionEnabled: prop(raw, "selectionEnabled", "SelectionEnabled") === true,
    checkoutEnabled: prop(raw, "checkoutEnabled", "CheckoutEnabled") === true,
  };
}

/** نشانگر «مقدار حاضر ولی نامعتبر»؛ با `null` (نامشخص) اشتباه نمی‌شود. */
const INVALID = Symbol("invalid-amount");
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;
const EXACT_DECIMAL = /^\d+(\.\d+)?$/;

/**
 * متن اعشاری دقیق. `null`/`""` یعنی نامشخص (قانونی)؛ هر شکل دیگری که اعشار دقیق غیرمنفی نباشد
 * نامعتبر است و هرگز به عدد/صفر تبدیل نمی‌شود.
 */
function decodeExactAmount(value: unknown): string | null | typeof INVALID {
  if (value === undefined || value === null) return null;
  // فقط متن دقیق پذیرفته می‌شود؛ عدد JSON (که ممکن است قبلاً گِرد شده باشد) یا شکل ناقص نامعتبر است.
  if (typeof value !== "string") return INVALID;
  return EXACT_DECIMAL.test(value) ? value : INVALID;
}

function asNonEmptyString(value: unknown): string | null {
  if (value === undefined || value === null) return null;
  const text = String(value).trim();
  return text.length > 0 ? text : null;
}

/**
 * TB-241/251: نوبت‌های یک تاریخ.
 * غیبت / آرایهٔ تهی / شکل نامعتبر از هم جدا می‌شوند؛ هرگز نوبتی ساخته/گرد نمی‌شود.
 * تیک‌های متنی فقط وقتی پذیرفته می‌شوند که دقیقاً همان عدد صحیح امن باشند (نه حدس/گردکردن).
 */
function decodeCapturedSlots(raw: unknown): { status: CapturedSlotsStatus; slots: StorefrontCapturedSlot[] } {
  if (raw === undefined || raw === null) return { status: "absent", slots: [] };
  if (!Array.isArray(raw)) return { status: "malformed", slots: [] };
  if (raw.length === 0) return { status: "empty", slots: [] };
  const slots: StorefrontCapturedSlot[] = [];
  for (const entry of raw) {
    const record = asRecord(entry);
    if (!record) return { status: "malformed", slots: [] };
    const slotKey = asNonEmptyString(prop(record, "slotKey", "SlotKey"));
    const opensAt = asNonEmptyString(prop(record, "opensAt", "OpensAt"));
    const closesAt = asNonEmptyString(prop(record, "closesAt", "ClosesAt"));
    const startTicks = asSafeIntegerTicks(prop(record, "startTicks", "StartTicks"));
    const endTicks = asSafeIntegerTicks(prop(record, "endTicks", "EndTicks"));
    if (
      !slotKey
      || !opensAt
      || !closesAt
      || startTicks === null
      || endTicks === null
      || startTicks >= endTicks
      || slots.some((existing) => existing.slotKey === slotKey)
    ) {
      return { status: "malformed", slots: [] };
    }
    slots.push({ slotKey, opensAt, closesAt, startTicks, endTicks });
  }
  return { status: "ok", slots };
}

/** تیک زمان‌فقط: عدد JSON امن، یا رشتهٔ ارقام صحیح در بازهٔ SafeInteger — هیچ گردکردنی. */
function asSafeIntegerTicks(value: unknown): number | null {
  if (typeof value === "number") {
    return Number.isSafeInteger(value) ? value : null;
  }
  if (typeof value === "string") {
    const text = value.trim();
    if (!/^-?\d+$/.test(text)) return null;
    try {
      const asBig = BigInt(text);
      if (asBig > BigInt(Number.MAX_SAFE_INTEGER) || asBig < BigInt(Number.MIN_SAFE_INTEGER)) {
        return null;
      }
      return Number(asBig);
    } catch {
      return null;
    }
  }
  return null;
}

/**
 * TB-237: توکن دقیق سرور (نسخه/شناسه/بازتاب) فقط وقتی **متن** باشد پذیرفته می‌شود. عدد JSON ممکن
 * است قبلاً گِرد شده باشد و `String()` یک `[object Object]` می‌سازد؛ هر دو نامعتبرند و `null`
 * («نبود») می‌دهند. هیچ‌گاه صفر/رشتهٔ ساختگی جای مقدار غایب نمی‌نشیند.
 */
function asExactTokenOrNull(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const text = value.trim();
  return text.length > 0 ? text : null;
}

function asIsoDateOrNull(value: unknown): string | null {
  const text = asNonEmptyString(value);
  return text && ISO_DATE.test(text) ? text : null;
}

function untrustedPreview(): StorefrontCapturedPreview {
  return {
    state: "untrusted",
    enabled: true,
    currency: null,
    groups: [],
    unavailableReason: "storefront.captured_preview.untrusted",
    selectionRevision: null,
    selectionEnabled: false,
    checkoutEnabled: false,
  };
}

export function toCustomerShippingMessage(cause: unknown, locale: Locale = "fa"): string {
  const fa = locale === "fa";
  if (cause instanceof StorefrontCartApiError) {
    if (
      cause.errorCode === "checkout.open_unpaid_limit_reached"
      || cause.errorCode === "checkout.reservation_commit_limit_reached"
    ) {
      return toCustomerCheckoutMessage(cause, locale);
    }
    switch (cause.errorCode) {
      case "shipping.firstname.required":
        return fa ? "نام الزامی است." : "First name is required.";
      case "shipping.lastname.required":
        return fa ? "نام خانوادگی الزامی است." : "Last name is required.";
      case "cart.version.conflict":
      case "checkout.version.conflict":
        return fa
          ? "سبد خرید شما هم‌زمان در جای دیگری تغییر کرده است. برای دیدن مبالغ و تعداد به‌روز به سبد برگردید و دوباره تلاش کنید."
          : "Your cart changed elsewhere. Return to the cart to see updated amounts, then try again.";
      case "cart.expired":
      case "checkout.cart.expired":
        return fa ? "سبد خرید منقضی شده است. لطفاً دوباره از سبد شروع کنید." : "The cart has expired. Please restart from the cart.";
      case "checkout.cart.empty":
        return fa ? "سبد خرید خالی است." : "The cart is empty.";
      // TB-237: کوپن در هیچ خطی از سبد پذیرفته نشد — امتناع صریح، نه «پذیرفته با تخفیف صفر».
      case "checkout.coupon.not_applicable":
        return fa
          ? "کد تخفیف برای اقلام این سبد قابل اعمال نیست. کد را بررسی کنید یا بدون آن ادامه دهید."
          : "This coupon code cannot be applied to the items in this cart. Check the code or continue without it.";
      case "storefront.captured_selection.coupon_unavailable":
        return fa
          ? "ثبت انتخاب ارسال همراه با کد تخفیف در این نسخه پشتیبانی نمی‌شود."
          : "Saving a shipping selection together with a coupon is not supported in this version.";
      case "storefront.captured_selection.conflict":
        return fa
          ? "شرایط ارسال یا مبلغ کالا تغییر کرده است. لطفاً انتخاب‌های خود را دوباره تأیید کنید."
          : "Shipping conditions or goods amount changed. Please confirm your choices again.";
      case "storefront.captured_selection.date_unavailable":
        return fa ? "تاریخ انتخاب‌شده برای این روش مجاز نیست." : "The selected date is not available for this method.";
      case "storefront.captured_selection.destination_unverified":
        return fa ? "نشانی انتخاب‌شده قابل تأیید نیست؛ مقصد را دوباره انتخاب کنید." : "The destination could not be verified. Choose it again.";
      case "storefront.captured_selection.intent_invalid":
        return fa ? "انتخاب ارسال ناقص است؛ هر گروه را دوباره تأیید کنید." : "The shipping selection is incomplete. Confirm every group again.";
      default:
        return toCustomerCartMessage(cause, locale);
    }
  }
  if (cause instanceof Error && isDisplayableServerDetail(cause.message, locale)) {
    return cause.message;
  }
  return fa ? "امکان ادامهٔ مرحلهٔ ارسال وجود ندارد." : "The shipping step cannot continue.";
}

export async function loadShippingProjection(input: {
  cartId: string;
  locale: Locale;
  provinceName?: string;
  cityName?: string;
  destination?: {
    countryId: string;
    administrativeAreaId?: string | null;
    cityId?: string | null;
  } | null;
  methodCode?: string;
  /** TB-237: همان قصد کوپنِ همین context؛ فاصله/تهی یعنی «بدون کوپن» (نه مقدار ذخیره‌شده). */
  couponCode?: string | null;
}): Promise<StorefrontShippingProjection> {
  const context = await loadStorefrontPromotionCheckoutContext(input.cartId);
  if (context.mode === "Unavailable") throw new StorefrontCartApiError(409, "checkout.price.changed");
  context.assertCurrent();
  const response = await fetch("/v1/storefront/shipping/projection", {
    method: "POST",
    cache: "no-store",
    headers: {
      "content-type": "application/json",
      ...cartHeaders(),
      ...customerAuthHeaders(),
    },
    body: JSON.stringify({
      cartId: input.cartId,
      provinceName: input.provinceName || null,
      cityName: input.cityName || null,
      destination: input.destination
        ? {
            countryId: input.destination.countryId,
            administrativeAreaId: input.destination.administrativeAreaId || null,
            cityId: input.destination.cityId || null,
          }
        : null,
      methodCode: input.methodCode || null,
      couponCode: context.mode === "Legacy" && input.couponCode?.trim() ? input.couponCode.trim() : null,
      ...(context.mode === "V2" ? { promotionInput: getShippingPromotionInput(context) } : {}),
      language: input.locale,
    }),
  });
  if (!response.ok) {
    await throwShippingError(response);
  }
  const projection = mapShippingProjection(await response.json());
  context.assertCurrent();
  return projection;
}

export async function saveShippingSelection(
  cartId: string,
  expectedCartVersion: number,
  selection: StorefrontShippingSelectionInput,
): Promise<StorefrontShippingDraft> {
  const context = await loadStorefrontPromotionCheckoutContext(cartId, expectedCartVersion);
  if (context.mode === "Unavailable" || (context.mode === "V2" && !selection.capturedGroups?.length))
    throw new StorefrontCartApiError(409, "checkout.price.changed");
  context.assertCurrent();
  const response = await fetch("/v1/storefront/shipping/selection", {
    method: "PUT",
    cache: "no-store",
    headers: {
      "content-type": "application/json",
      ...cartHeaders(),
      ...customerAuthHeaders(),
    },
    body: JSON.stringify({
      cartId,
      expectedCartVersion,
      firstName: selection.firstName,
      lastName: selection.lastName,
      recipientName: selection.recipientName,
      contactMobile: selection.contactMobile,
      provinceName: selection.provinceName,
      cityName: selection.cityName,
      postalAddress: selection.postalAddress,
      postalCode: selection.postalCode,
      savedAddressId: selection.savedAddressId || null,
      shippingMethodCode: selection.shippingMethodCode,
      selectedDeliveryDate: selection.selectedDeliveryDate,
      selectedDeliveryTimeWindow: selection.selectedDeliveryTimeWindow,
      customerNote: selection.customerNote || null,
      shippingGroups: selection.shippingGroups && selection.shippingGroups.length > 0
        ? selection.shippingGroups.map((group) => ({
            shippingMethodCode: group.shippingMethodCode,
            cartLineIds: group.cartLineIds,
            serviceCode: group.serviceCode || null,
            optionCode: group.optionCode || null,
            // TB-150: زمان‌بندی مستقل همین گروه؛ سرور آن را در برابر حداقل تاریخ همین گروه
            // اعتبارسنجی می‌کند. نبود آن در سبد چندگروهی fail-closed رد می‌شود.
            selectedDeliveryDate: group.selectedDeliveryDate || null,
            selectedDeliveryTimeWindow: group.selectedDeliveryTimeWindow || null,
          }))
        : null,
      // TB-237: انتخاب capture‌شدهٔ گروه‌ها فقط با بازتاب دقیق همان پاسخ موفق؛ هرگز مخلوط با
      // `shippingGroups` قدیمی، و همیشه با نسخهٔ انتخاب و کوپنِ همان context.
      // TB-237-R1: بدنهٔ گروه capture‌شده فقط همان کلیدهای bind‌شدهٔ DTO سرور را دارد؛ هیچ نام
      // خواندنی (confirmation*) و هیچ shorthand قدیمی (shippingMethodCode/cartLineIds/window) نه.
      capturedGroups: selection.capturedGroups && selection.capturedGroups.length > 0
        ? selection.capturedGroups.map((group) => ({
            groupKey: group.groupKey,
            serviceCode: group.serviceCode,
            optionCode: group.optionCode,
            selectedDeliveryDate: group.selectedDeliveryDate,
            expectedSnapshotId: group.expectedSnapshotId,
            expectedSourceRevision: group.expectedSourceRevision,
            expectedSelectionVersion: group.expectedSelectionVersion,
            expectedAreaGroupId: group.expectedAreaGroupId,
            expectedRateRowId: group.expectedRateRowId,
            expectedGoodsAmount: group.expectedGoodsAmount,
            // TB-241/242: exact server ticks must reach PUT; omitting them drops the chosen slot.
            selectedSlotStartTicks: group.selectedSlotStartTicks ?? null,
            selectedSlotEndTicks: group.selectedSlotEndTicks ?? null,
          }))
        : null,
      expectedSelectionRevision: selection.expectedSelectionRevision ?? null,
      couponCode: context.mode === "Legacy" && selection.couponCode?.trim() ? selection.couponCode.trim() : null,
      ...(context.mode === "V2" ? { promotionInput: getShippingPromotionInput(context) } : {}),
    }),
  });
  if (!response.ok) {
    await throwShippingError(response);
  }
  const draft = mapDraft(await response.json());
  context.assertCurrent();
  if (!draft) throw new StorefrontCartApiError(500, "پاسخ ذخیرهٔ ارسال نامعتبر است.");
  return draft;
}

function readOrCreateShippingIdempotency(): string {
  if (typeof window === "undefined") return crypto.randomUUID();
  const existing = window.sessionStorage.getItem(SHIPPING_IDEMPOTENCY_KEY);
  if (existing) return existing;
  const created = crypto.randomUUID();
  window.sessionStorage.setItem(SHIPPING_IDEMPOTENCY_KEY, created);
  return created;
}

export function writeStoredCheckoutId(checkoutId: string | null): void {
  if (typeof window === "undefined") return;
  if (!checkoutId) {
    window.sessionStorage.removeItem(CHECKOUT_ID_KEY);
    return;
  }
  window.sessionStorage.setItem(CHECKOUT_ID_KEY, checkoutId);
}

export function readStoredCheckoutId(): string | null {
  if (typeof window === "undefined") return null;
  return window.sessionStorage.getItem(CHECKOUT_ID_KEY);
}

/**
 * مسیر قدیمی commit زودهنگام ارسال (checkoutId-محور). دیگر در مسیر عادی «ادامه به پرداخت» استفاده
 * نمی‌شود: ناوبری ارسال → پرداخت فقط پیش‌نویس را ذخیره می‌کند و سبد Active را نگه می‌دارد، و ساخت
 * سفارش/رزرو تنها با کلیک نهایی پرداخت (start-payment سبد-محور) انجام می‌شود.
 * فقط برای بازیابی صریح جریان قدیمی نگه داشته شده است — هیچ فراخوان خودکار ندارد.
 */
export async function commitShippingToPayment(
  cartId: string,
  expectedCartVersion: number,
  expectedSelectionRevision?: string | null,
): Promise<StorefrontCheckoutPage> {
  const { mapStorefrontCheckout } = await import("./storefront-checkout-api.ts");
  const response = await fetch("/v1/storefront/shipping/commit", {
    method: "POST",
    cache: "no-store",
    headers: {
      "content-type": "application/json",
      ...cartHeaders(),
      ...customerAuthHeaders(),
    },
    body: JSON.stringify({
      cartId,
      expectedCartVersion,
      idempotencyKey: readOrCreateShippingIdempotency(),
      couponCode: readStoredCouponCode(),
      // TB-241-R1: capture commit CAS token must reach the Host (was previously dropped → intent_invalid 500).
      expectedSelectionRevision: expectedSelectionRevision ?? null,
    }),
  });
  if (!response.ok) {
    await throwShippingError(response);
  }
  const page = mapStorefrontCheckout(await response.json());
  if (!page) {
    throw new StorefrontCartApiError(500, "پاسخ ثبت ارسال نامعتبر است.");
  }
  if (page.checkoutId) {
    writeStoredCheckoutId(page.checkoutId);
    persistCommittedCheckoutAndDetachActiveCart(page.checkoutId, page.cartId);
    if (typeof window !== "undefined") {
      window.sessionStorage.removeItem(SHIPPING_IDEMPOTENCY_KEY);
    }
  }
  return page;
}

export function readCartIdOrThrow(): string {
  const session = readCartSession();
  if (!session.cartId) {
    throw new StorefrontCartApiError(400, "سبد خرید پیدا نشد.");
  }
  return session.cartId;
}
