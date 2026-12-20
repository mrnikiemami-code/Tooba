import type { Locale } from "./locale.ts";

/** رشته‌های مرکزی صندوق درخواست‌های مشارکت فروشنده (fa/en). */
export type SellerParticipationMessages = {
  navLabel: string;
  title: string;
  subtitle: string;
  sourceLive: string;
  sourceLoading: string;
  sourceError: string;
  requestCount: (n: string) => string;
  filterAll: string;
  filterPending: string;
  filterAccepted: string;
  filterDeclined: string;
  filterExpired: string;
  filterSuperseded: string;
  empty: string;
  emptyDetail: string;
  loadFailed: string;
  denied: string;
  deniedDetail: string;
  backToList: string;
  deadline: string;
  effectiveRange: string;
  roles: string;
  status: string;
  createdAt: string;
  respondedAt: string;
  accept: string;
  decline: string;
  submitting: string;
  respondFailed: string;
  notOpenNotice: string;
  readOnlyNotice: string;
  letterHeading: string;
};

const fa: SellerParticipationMessages = {
  navLabel: "درخواست‌های مشارکت",
  title: "درخواست‌های مشارکت",
  subtitle: "کمپین‌هایی که برای مشارکت شما به این فروشگاه ارسال شده است.",
  sourceLive: "دادهٔ زندهٔ Host",
  sourceLoading: "در حال بارگذاری",
  sourceError: "اتصال Host برقرار نیست",
  requestCount: (n) => `${n} درخواست`,
  filterAll: "همه",
  filterPending: "در انتظار پاسخ",
  filterAccepted: "پذیرفته‌شده",
  filterDeclined: "ردشده",
  filterExpired: "منقضی‌شده",
  filterSuperseded: "جایگزین‌شده",
  empty: "درخواست مشارکتی وجود ندارد",
  emptyDetail: "پس از تأیید کمپین توسط مدیر، درخواست مشارکت در همین صندوق نمایش داده می‌شود.",
  loadFailed: "خواندن درخواست‌های مشارکت ممکن نشد.",
  denied: "دسترسی مجاز نیست",
  deniedDetail: "این درخواست متعلق به فروشندهٔ دیگری است یا پیدا نشد.",
  backToList: "بازگشت به فهرست",
  deadline: "مهلت پاسخ",
  effectiveRange: "بازهٔ اجرا",
  roles: "نقش‌ها",
  status: "وضعیت",
  createdAt: "تاریخ ارسال",
  respondedAt: "تاریخ پاسخ",
  accept: "تأیید مشارکت",
  decline: "رد مشارکت",
  submitting: "در حال ثبت…",
  respondFailed: "ثبت پاسخ ناموفق بود.",
  notOpenNotice: "مهلت پاسخ این درخواست گذشته است یا دیگر قابل پاسخ نیست.",
  readOnlyNotice: "این درخواست فقط‌خواندنی است.",
  letterHeading: "نامهٔ درخواست مشارکت",
};

const en: SellerParticipationMessages = {
  navLabel: "Participation requests",
  title: "Participation requests",
  subtitle: "Campaigns sent to this store for your participation.",
  sourceLive: "Live Host data",
  sourceLoading: "Loading",
  sourceError: "Host connection unavailable",
  requestCount: (n) => `${n} requests`,
  filterAll: "All",
  filterPending: "Awaiting response",
  filterAccepted: "Accepted",
  filterDeclined: "Declined",
  filterExpired: "Expired",
  filterSuperseded: "Superseded",
  empty: "No participation requests",
  emptyDetail: "Once an administrator confirms a campaign, the participation request appears in this inbox.",
  loadFailed: "Could not load participation requests.",
  denied: "Access denied",
  deniedDetail: "This request belongs to another seller or was not found.",
  backToList: "Back to list",
  deadline: "Response deadline",
  effectiveRange: "Campaign period",
  roles: "Roles",
  status: "Status",
  createdAt: "Sent",
  respondedAt: "Responded",
  accept: "Accept participation",
  decline: "Decline participation",
  submitting: "Submitting…",
  respondFailed: "Could not submit your response.",
  notOpenNotice: "The response deadline has passed or this request can no longer be answered.",
  readOnlyNotice: "This request is read-only.",
  letterHeading: "Participation request letter",
};

const resources: Readonly<Record<Locale, SellerParticipationMessages>> = { fa, en };

export function sellerParticipationMessagesFor(locale: Locale): SellerParticipationMessages {
  return resources[locale] ?? fa;
}
