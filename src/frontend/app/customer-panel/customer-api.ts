/**
 * کلاینت پنل مشتری. نشست از کوکی HttpOnly از طریق BFF same-origin منتقل می‌شود.
 */

import { bffFetchHeaders } from "../../lib/auth/browser-session.ts";
import { customerDisplayName } from "../../lib/i18n/messages.ts";

export const CUSTOMER_DEV_ACTOR_HEADER = "X-Tooba-Dev-Actor-User-Id";
export const DEFAULT_CUSTOMER_DEV_ACTOR_ID = "aaaaaaaa-aaaa-4aaa-8aaa-000000000009";

export interface CustomerOrderListItem {
  checkoutId: string;
  reference: string;
  submittedAt: string;
  sellerCount: number;
  itemCount: number;
  payableAmount: number;
  currency: string;
  paymentState: string;
  status: string;
}

export interface CustomerDashboardPage {
  actorUserId: string;
  displayName: string;
  totalOrders: number;
  pendingOrders: number;
  paidOrders: number;
  wishlistAvailable: boolean;
  wishlistCount: number;
  addressBookAvailable: boolean;
  addressBookCount: number;
  recentOrders: CustomerOrderListItem[];
}

export interface CustomerProfilePage {
  actorUserId: string;
  displayName: string;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  contactMobile: string | null;
  birthDate: string | null;
  bio: string | null;
  lastShippingAddress: string | null;
  emailEditable: boolean;
  mobileEditable: boolean;
  avatarUploadAvailable: boolean;
  nationalCodeEditable: boolean;
  addressEditable: boolean;
  editable: boolean;
}

export interface CustomerOrderLine {
  offerId: string;
  title: string;
  sellerDisplayName: string;
  quantity: number;
  unitAmount: number;
  linePayable: number;
  currency: string;
}

export interface CustomerSellerOrder {
  sellerOrderId: string;
  orderNumber: string;
  sellerPartyId: string;
  sellerDisplayName: string;
  status: string;
  paymentState: string;
  payableAmount: number;
  currency: string;
  lines: CustomerOrderLine[];
}

export interface CustomerOrderDetailPage {
  checkoutId: string;
  reference: string;
  submittedAt: string;
  status: string;
  paymentState: string;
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
  sellerOrders: CustomerSellerOrder[];
  paymentId?: string | null;
  canRetryUnpaid?: boolean;
}

function recordOf(value: unknown): Record<string, unknown> | null {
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

function nullableText(value: unknown): string | null {
  return value == null || String(value).length === 0 ? null : String(value);
}

/** مبلغ snapshot سفارش را با رقم فارسی نمایش می‌دهد. */
export function formatCustomerMoney(amount: number, currency = "IRR"): string {
  const digits = new Intl.NumberFormat("fa-IR").format(amount);
  return currency === "IRR" ? `${digits} ریال` : `${digits} ${currency}`;
}

/** وضعیت Order/Payment را بدون واژهٔ داخلی به فارسی تبدیل می‌کند. */
export function formatCustomerOrderStatus(status: string): string {
  switch (status) {
    case "Paid":
      return "پرداخت‌شده";
    case "PendingPayment":
    case "Submitted":
      return "در انتظار پرداخت";
    case "Failed":
      return "پرداخت ناموفق";
    case "Expired":
    case "PaymentExpired":
    case "AwaitingPaymentExpired":
      return "مهلت پرداخت این سفارش به پایان رسیده است.";
    case "ReservationRequested":
      return "در انتظار بررسی";
    case "Cancelled":
      return "لغو شده";
    case "Mixed":
      return "در حال پردازش";
    default:
      return status || "نامشخص";
  }
}

/** رنگ وضعیت backend را بدون استنتاج وضعیت تجاری در UI برمی‌گرداند. */
export function customerStatusClasses(status: string): string {
  switch (status) {
    case "Paid":
      return "bg-emerald-50 text-emerald-700";
    case "Failed":
    case "Cancelled":
    case "Expired":
    case "PaymentExpired":
    case "AwaitingPaymentExpired":
      return "bg-red-50 text-red-700";
    default:
      return "bg-amber-50 text-amber-700";
  }
}

/** ردیف فهرست سفارش را از JSON Host نگاشت می‌کند. */
export function mapCustomerOrder(value: unknown): CustomerOrderListItem | null {
  const item = recordOf(value);
  if (!item) return null;
  const checkoutId = text(prop(item, "checkoutId", "CheckoutId"));
  if (!checkoutId) return null;
  return {
    checkoutId,
    reference: text(prop(item, "reference", "Reference"), checkoutId),
    submittedAt: text(prop(item, "submittedAt", "SubmittedAt")),
    sellerCount: number(prop(item, "sellerCount", "SellerCount")),
    itemCount: number(prop(item, "itemCount", "ItemCount")),
    payableAmount: number(prop(item, "payableAmount", "PayableAmount")),
    currency: text(prop(item, "currency", "Currency"), "IRR"),
    paymentState: text(prop(item, "paymentState", "PaymentState")),
    status: text(prop(item, "status", "Status")),
  };
}

/** داشبورد زنده را نگاشت می‌کند و شمارندهٔ ساختگی نمی‌سازد. */
export function mapCustomerDashboard(value: unknown, culture?: string): CustomerDashboardPage | null {
  const item = recordOf(value);
  if (!item) return null;
  const actorUserId = text(prop(item, "actorUserId", "ActorUserId"));
  if (!actorUserId) return null;
  const recentRaw = prop(item, "recentOrders", "RecentOrders");
  return {
    actorUserId,
    displayName: customerDisplayName(text(prop(item, "displayName", "DisplayName")), culture),
    totalOrders: number(prop(item, "totalOrders", "TotalOrders")),
    pendingOrders: number(prop(item, "pendingOrders", "PendingOrders")),
    paidOrders: number(prop(item, "paidOrders", "PaidOrders")),
    wishlistAvailable: prop(item, "wishlistAvailable", "WishlistAvailable") === true,
    wishlistCount: number(prop(item, "wishlistCount", "WishlistCount")),
    addressBookAvailable: prop(item, "addressBookAvailable", "AddressBookAvailable") === true,
    addressBookCount: number(prop(item, "addressBookCount", "AddressBookCount")),
    recentOrders: Array.isArray(recentRaw)
      ? recentRaw.map(mapCustomerOrder).filter((row): row is CustomerOrderListItem => row !== null)
      : [],
  };
}

/** پروفایل مشتری را از Host نگاشت می‌کند. */
export function mapCustomerProfile(value: unknown, culture?: string): CustomerProfilePage | null {
  const item = recordOf(value);
  if (!item) return null;
  const actorUserId = text(prop(item, "actorUserId", "ActorUserId"));
  if (!actorUserId) return null;
  return {
    actorUserId,
    displayName: customerDisplayName(text(prop(item, "displayName", "DisplayName")), culture),
    firstName: nullableText(prop(item, "firstName", "FirstName")),
    lastName: nullableText(prop(item, "lastName", "LastName")),
    email: nullableText(prop(item, "email", "Email")),
    contactMobile: nullableText(prop(item, "contactMobile", "ContactMobile")),
    birthDate: nullableText(prop(item, "birthDate", "BirthDate")),
    bio: nullableText(prop(item, "bio", "Bio")),
    lastShippingAddress: nullableText(prop(item, "lastShippingAddress", "LastShippingAddress")),
    emailEditable: prop(item, "emailEditable", "EmailEditable") === true,
    mobileEditable: prop(item, "mobileEditable", "MobileEditable") === true,
    avatarUploadAvailable: prop(item, "avatarUploadAvailable", "AvatarUploadAvailable") === true,
    nationalCodeEditable: prop(item, "nationalCodeEditable", "NationalCodeEditable") === true,
    addressEditable: prop(item, "addressEditable", "AddressEditable") === true,
    editable: prop(item, "editable", "Editable") === true,
  };
}

/** جزئیات checkout مشتری را با خطوط seller-scoped نگاشت می‌کند. */
export function mapCustomerOrderDetail(value: unknown): CustomerOrderDetailPage | null {
  const item = recordOf(value);
  if (!item) return null;
  const checkoutId = text(prop(item, "checkoutId", "CheckoutId"));
  if (!checkoutId) return null;
  const sellersRaw = prop(item, "sellerOrders", "SellerOrders");
  const sellerOrders = Array.isArray(sellersRaw)
    ? sellersRaw.flatMap((sellerValue): CustomerSellerOrder[] => {
        const seller = recordOf(sellerValue);
        if (!seller) return [];
        const linesRaw = prop(seller, "lines", "Lines");
        const lines = Array.isArray(linesRaw)
          ? linesRaw.flatMap((lineValue): CustomerOrderLine[] => {
              const line = recordOf(lineValue);
              if (!line) return [];
              return [{
                offerId: text(prop(line, "offerId", "OfferId")),
                title: text(prop(line, "title", "Title"), "کالای سفارش"),
                sellerDisplayName: text(prop(line, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
                quantity: number(prop(line, "quantity", "Quantity")),
                unitAmount: number(prop(line, "unitAmount", "UnitAmount")),
                linePayable: number(prop(line, "linePayable", "LinePayable")),
                currency: text(prop(line, "currency", "Currency"), "IRR"),
              }];
            })
          : [];
        return [{
          sellerOrderId: text(prop(seller, "sellerOrderId", "SellerOrderId")),
          orderNumber: text(prop(seller, "orderNumber", "OrderNumber")),
          sellerPartyId: text(prop(seller, "sellerPartyId", "SellerPartyId")),
          sellerDisplayName: text(prop(seller, "sellerDisplayName", "SellerDisplayName"), "فروشنده"),
          status: text(prop(seller, "status", "Status")),
          paymentState: text(prop(seller, "paymentState", "PaymentState")),
          payableAmount: number(prop(seller, "payableAmount", "PayableAmount")),
          currency: text(prop(seller, "currency", "Currency"), "IRR"),
          lines,
        }];
      })
    : [];
  return {
    checkoutId,
    reference: text(prop(item, "reference", "Reference"), checkoutId),
    submittedAt: text(prop(item, "submittedAt", "SubmittedAt")),
    status: text(prop(item, "status", "Status")),
    paymentState: text(prop(item, "paymentState", "PaymentState")),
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
    paymentId: nullableText(prop(item, "paymentId", "PaymentId")),
    canRetryUnpaid: prop(item, "canRetryUnpaid", "CanRetryUnpaid") === true,
  };
}

/**
 * هدر BFF مشتری؛ SessionId در JavaScript قابل خواندن نیست.
 */
export function customerAuthHeaders(json = false): Record<string, string> {
  return bffFetchHeaders(json);
}

function headers(json = false): Record<string, string> {
  return customerAuthHeaders(json);
}

async function read(path: string): Promise<{ ok: boolean; status: number; payload: unknown }> {
  try {
    const response = await fetch(path, { credentials: "include", headers: headers() });
    return { ok: response.ok, status: response.status, payload: await response.json().catch(() => null) };
  } catch {
    return { ok: false, status: 0, payload: null };
  }
}


/** داشبورد مشتری را از BFF می‌خواند. */
export async function loadCustomerDashboard(culture?: string): Promise<CustomerDashboardPage | null> {
  const response = await read("/api/customer/dashboard");
  return response.ok ? mapCustomerDashboard(response.payload, culture) : null;
}

/** پروفایل مشتری را از Host می‌خواند. */
export async function loadCustomerProfile(culture?: string): Promise<CustomerProfilePage | null> {
  const response = await read("/api/customer/profile");
  return response.ok ? mapCustomerProfile(response.payload, culture) : null;
}

/** سفارش‌های مشتری را از Host می‌خواند. */
export async function loadCustomerOrders(): Promise<CustomerOrderListItem[] | null> {
  const response = await read("/api/customer/orders");
  if (!response.ok || !Array.isArray(response.payload)) return null;
  return response.payload.map(mapCustomerOrder).filter((row): row is CustomerOrderListItem => row !== null);
}

/** جزئیات سفارش متعلق به مشتری نشست را می‌خواند. */
export async function loadCustomerOrderDetail(checkoutId: string): Promise<CustomerOrderDetailPage | null> {
  const response = await read(`/api/customer/orders/${encodeURIComponent(checkoutId)}`);
  return response.ok ? mapCustomerOrderDetail(response.payload) : null;
}

/** تلاش مجدد همان سفارش پس از مهلت پرداخت. */
export async function retryCustomerUnpaidOrder(
  checkoutId: string,
): Promise<{ ok: true; page: CustomerOrderDetailPage } | { ok: false; message: string }> {
  try {
    const response = await fetch(`/api/customer/orders/${encodeURIComponent(checkoutId)}/retry-unpaid`, {
      method: "POST",
      credentials: "include",
      headers: headers(true),
    });
    const payload = await response.json().catch(() => null);
    if (!response.ok) {
      const record = payload && typeof payload === "object" ? payload as Record<string, unknown> : null;
      const detail = record ? String(record.detail ?? record.title ?? "") : "";
      return { ok: false, message: detail || "این سفارش در حال حاضر قابل تأمین نیست." };
    }
    const page = mapCustomerOrderDetail(payload);
    return page ? { ok: true, page } : { ok: false, message: "سفارش پیدا نشد." };
  } catch {
    return { ok: false, message: "امکان تلاش مجدد پرداخت الان وجود ندارد." };
  }
}
