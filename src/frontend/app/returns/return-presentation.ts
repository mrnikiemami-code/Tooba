import { type RefundDestination, type AdminReturnWorkCounts, type ReturnWorkQueueSelection } from "./return-contracts.ts";

/** مقصد بازگشت وجه را نرمال می‌کند؛ مقدار ناشناخته → OriginalPayment. */
export function normalizeRefundDestination(value: unknown): RefundDestination {
  // Host may serialize enum as number (Wallet=1) or string.
  if (typeof value === "number") {
    return value === 1 ? "Wallet" : "OriginalPayment";
  }
  const raw = (value == null ? "" : String(value)).trim();
  if (raw === "1" || raw === "Wallet" || raw === "wallet") return "Wallet";
  return "OriginalPayment";
}

/** برچسب فارسی مقصد بازگشت وجه. */
export function formatRefundDestination(destination: RefundDestination | string): string {
  return normalizeRefundDestination(destination) === "Wallet" ? "کیف پول" : "پرداخت اصلی";
}

export const RETURN_WORK_STRIPS: { id: ReturnWorkQueueSelection; labelFa: string; countKey: keyof AdminReturnWorkCounts }[] = [
  { id: "open", labelFa: "همهٔ کارهای باز", countKey: "allOpen" },
  { id: "receiving", labelFa: "دریافت کالا", countKey: "receiving" },
  { id: "decision", labelFa: "بررسی و تصمیم", countKey: "decision" },
  { id: "refund", labelFa: "پیگیری بازگشت وجه", countKey: "refund" },
  { id: "refund_failed", labelFa: "بازگشت وجه ناموفق", countKey: "refundFailed" },
  { id: "disposition", labelFa: "تعیین تکلیف کالا", countKey: "disposition" },
  { id: "history", labelFa: "سابقه", countKey: "history" },
];

/**
 * TB-275: ONE canonical selection token from any legacy queue token or new stage token. It mirrors the server's own
 * translation, so a bookmarked `?queueFilter=refund_needed` link lands on the same strip the server would select, and
 * an unknown token falls back to the honest active set instead of "everything".
 */
export function normalizeReturnWorkSelection(raw: string | null | undefined): ReturnWorkQueueSelection {
  const token = (raw ?? "").trim().toLowerCase();
  switch (token) {
    case "":
    case "all":
      return "open";
    case "pending_review":
      return "decision";
    case "approved":
    case "refund_needed":
    case "refund_pending":
      return "refund";
    case "refund_failed":
      return "refund_failed";
    case "completed":
    case "rejected":
      return "history";
    case "open":
    case "receiving":
    case "decision":
    case "refund":
    case "disposition":
    case "history":
      return token;
    default:
      return "open";
  }
}

/** Reads the initial selection of a queue page from its URL (legacy tokens included), once. */
export function readReturnWorkSelectionFromUrl(search: string): ReturnWorkQueueSelection {
  const params = new URLSearchParams(search.startsWith("?") ? search : `?${search}`);
  return normalizeReturnWorkSelection(params.get("workCategory") ?? params.get("queueFilter"));
}

/**
 * Writes the current selection into the URL as ONE canonical token and drops the legacy one, so returning from the
 * case workspace restores the same strip without ever carrying both an old and a new filter.
 */
export function writeReturnWorkSelectionToUrl(search: string, selection: ReturnWorkQueueSelection): string {
  const params = new URLSearchParams(search.startsWith("?") ? search : `?${search}`);
  params.delete("queueFilter");
  if (selection === "open") params.delete("workCategory");
  else params.set("workCategory", selection);
  const query = params.toString();
  return query ? `?${query}` : "";
}

/** TB-275: the Persian label of one work stage (the queue row badge and the workspace heading share it). */export function formatReturnWorkCategory(category: string | null | undefined): string {
  const labels: Record<string, string> = {
    receiving: "دریافت کالا",
    decision: "بررسی و تصمیم",
    refund: "بازگشت وجه",
    refund_failed: "بازگشت وجه ناموفق",
    disposition: "تعیین تکلیف کالا",
    settled: "تسویه‌شده",
    closed: "بسته‌شده",
  };
  return labels[category ?? ""] ?? "نامشخص";
}

/** TB-275: the badge tone of one work stage. */
export function returnWorkBadgeClass(category: string | null | undefined): string {
  const tone =
    category === "settled"
      ? "bg-emerald-50 text-emerald-700"
      : category === "refund_failed"
        ? "bg-red-50 text-red-700"
        : category === "disposition" || category === "receiving"
          ? "bg-amber-50 text-amber-700"
          : category === "refund" || category === "decision"
            ? "bg-blue-50 text-[#2563EB]"
            : "bg-gray-50 text-gray-600";
  return `inline-flex rounded-xl px-3 py-1 text-xs font-bold ${tone}`;
}

/** TB-275: the inspection token of one received line. */
export function formatReturnCondition(condition: string): string {
  return condition === "Damaged" ? "معیوب" : "سالم";
}

/**
 * TB-277: the STORED physical disposition of one line, in operator language. `None` is the honest "not decided yet"
 * answer (never "completed"), a saleable restock carries its exact restocked portion so the requested quantity is never
 * read as wholly saleable, and an unknown token is shown as unknown instead of being guessed.
 */
export function formatReturnDisposition(
  disposition: string | null | undefined,
  saleableRestockedQuantity?: number | null,
): string {
  switch (disposition) {
    case "SaleableRestock":
      return typeof saleableRestockedQuantity === "number"
        ? `برگشت به موجودی قابل فروش (${new Intl.NumberFormat("fa-IR").format(saleableRestockedQuantity)})`
        : "برگشت به موجودی قابل فروش";
    case "DamagedNonSaleable":
      return "غیرقابل فروش (معیوب)";
    case "None":
      return "تعیین‌نشده";
    default:
      return "نامشخص";
  }
}

export type ReturnQueueFilter =
  | "all"
  | "pending_review"
  | "approved"
  | "refund_needed"
  | "refund_pending"
  | "refund_failed"
  | "completed"
  | "rejected";

export const RETURN_QUEUE_FILTERS: { id: ReturnQueueFilter; labelFa: string }[] = [
  { id: "all", labelFa: "همه" },
  { id: "pending_review", labelFa: "در انتظار بررسی" },
  { id: "approved", labelFa: "تأییدشده" },
  { id: "refund_needed", labelFa: "نیازمند بازگشت وجه" },
  { id: "refund_pending", labelFa: "بازگشت وجه در انتظار" },
  { id: "refund_failed", labelFa: "بازگشت وجه ناموفق" },
  { id: "completed", labelFa: "تکمیل‌شده" },
  { id: "rejected", labelFa: "ردشده" },
];

/**
 * TB-276: the Order line snapshot publishes the stored unit CODE (`pcs`, `kg`, …). The operator surface shows the
 * Persian display of the standard codes a line can carry and passes any other code through unchanged — the unit is
 * never derived, converted or summed here.
 */
const UNIT_LABELS_FA: Record<string, string> = {
  pcs: "عدد",
  piece: "عدد",
  unit: "واحد",
  kg: "کیلوگرم",
  g: "گرم",
  gr: "گرم",
  m: "متر",
  cm: "سانتی‌متر",
  l: "لیتر",
  ml: "میلی‌لیتر",
  pack: "بسته",
  box: "جعبه",
  set: "ست",
  pair: "جفت",
};

/** Display label of one stored unit code; an unknown code is shown exactly as stored. */
export function formatUnitLabel(unitLabel: string | null | undefined): string {
  const raw = (unitLabel ?? "").trim();
  if (!raw) return "واحد";
  return UNIT_LABELS_FA[raw.toLowerCase()] ?? raw;
}

/** وضعیت مرجوعی را برای UI فارسی می‌کند. */
export function formatReturnStatus(status: string): string {
  const labels: Record<string, string> = {
    Requested: "در انتظار بررسی",
    Approved: "تأیید شده",
    Rejected: "رد شده",
    RefundProcessing: "در حال بازگشت وجه",
    Completed: "تکمیل شده",
    RefundFailed: "بازگشت وجه ناموفق",
    Cancelled: "لغو شده",
  };
  return labels[status] ?? (status || "نامشخص");
}

/** وضعیت جداگانهٔ بازگشت وجه در صف کار Admin. */
export function formatRefundLifecycleStatus(status: string): string {
  const labels: Record<string, string> = {
    none: "بدون بازگشت وجه",
    pending: "در انتظار بازگشت وجه",
    failed: "بازگشت وجه ناموفق",
    completed: "بازگشت وجه تکمیل‌شده",
  };
  return labels[status] ?? (status || "نامشخص");
}

/** badge وضعیت بازگشت وجه در صف کار. */
export function refundLifecycleBadgeClass(status: string): string {
  const tone =
    status === "completed"
      ? "bg-emerald-50 text-emerald-700"
      : status === "failed"
        ? "bg-red-50 text-red-700"
        : status === "pending"
          ? "bg-blue-50 text-[#2563EB]"
          : "bg-gray-50 text-gray-600";
  return `inline-flex rounded-xl px-3 py-1 text-xs font-bold ${tone}`;
}

/** وضعیت تلاش refund را فارسی می‌کند. */
export function formatRefundAttemptStatus(status: string): string {
  const labels: Record<string, string> = {
    Pending: "در انتظار",
    Succeeded: "موفق",
    Failed: "ناموفق",
  };
  return labels[status] ?? (status || "نامشخص");
}

function returnStatusClasses(status: string): string {
  switch (status) {
    case "Completed":
      return "bg-emerald-50 text-emerald-700";
    case "Rejected":
    case "RefundFailed":
    case "Cancelled":
      return "bg-red-50 text-red-700";
    case "RefundProcessing":
    case "Approved":
      return "bg-blue-50 text-[#2563EB]";
    default:
      return "bg-amber-50 text-amber-700";
  }
}

/** badge وضعیت مرجوعی. */
export function returnStatusBadgeClass(status: string): string {
  return `inline-flex rounded-xl px-3 py-1 text-xs font-bold ${returnStatusClasses(status)}`;
}

/** تاریخ ISO را برای نمایش فارسی برمی‌گرداند. */
export function formatReturnDate(value: string | null | undefined): string {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? value
    : new Intl.DateTimeFormat("fa-IR", { year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit" }).format(date);
}

/**
 * TB-278: the Persian explanation of ONE eligibility blocker token. Unknown tokens are shown as "not available now"
 * instead of being guessed into a wrong business reason.
 */
export function formatReturnEligibilityBlocker(code: string | null | undefined): string {
  switch ((code ?? "").trim()) {
    case "not_paid":
      return "پرداخت این سفارش تکمیل نشده است.";
    case "not_delivered":
      return "این قلم هنوز تحویل نشده است.";
    case "window_expired":
      return "بازهٔ مجاز مرجوعی این قلم به پایان رسیده است.";
    case "nothing_returnable":
      return "مقدار قابل مرجوعی این قلم تمام شده است.";
    case "non_returnable":
      return "این قلم قابل مرجوع کردن نیست.";
    case "fulfillment_missing":
      return "وضعیت ارسال این فروشنده ثبت نشده است.";
    case "unit_precision_unavailable":
      return "دقت واحد این قلم از سفارش قابل تأیید نیست؛ مرجوعی این قلم ممکن نیست.";
    case "order_missing":
      return "این سفارش پیدا نشد.";
    default:
      return "این قلم در حال حاضر قابل مرجوع کردن نیست.";
  }
}
