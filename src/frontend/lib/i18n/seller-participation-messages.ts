import type { RegistryLocaleDefinition } from "./registry-locale-model.ts";

/** رشته‌های مرکزی صندوق درخواست‌های مشارکت فروشنده (FA/EN/RU). */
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
  termsUnavailable: string;
  statusPending: string;
  roleSelling: string;
  roleGiftSupplier: string;
  previous: string;
  next: string;
  retry: string;
};

const fa: SellerParticipationMessages = {
  navLabel: "درخواست‌های مشارکت",
  title: "درخواست‌های مشارکت",
  subtitle: "کمپین‌هایی که برای مشارکت شما به این فروشگاه ارسال شده است.",
  sourceLive: "",
  sourceLoading: "در حال بارگذاری",
  sourceError: "دریافت اطلاعات ممکن نیست",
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
  termsUnavailable: "شرایط مالی، مزایا و کالاهای مشمول هنوز ثبت نشده‌اند. تأیید مشارکت تا تکمیل این اطلاعات ممکن نیست.",
  statusPending: "در انتظار پاسخ شما",
  roleSelling: "فروشندهٔ کالا",
  roleGiftSupplier: "تأمین‌کنندهٔ هدیه",
  previous: "قبلی", next: "بعدی", retry: "تلاش مجدد",
};

const en: SellerParticipationMessages = {
  navLabel: "Participation requests",
  title: "Participation requests",
  subtitle: "Campaigns sent to this store for your participation.",
  sourceLive: "",
  sourceLoading: "Loading",
  sourceError: "Information unavailable",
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
  termsUnavailable: "Funding terms, benefits and applicable items have not been recorded. You cannot accept until they are complete.",
  statusPending: "Awaiting your response",
  roleSelling: "Selling seller",
  roleGiftSupplier: "Gift supplier",
  previous: "Previous", next: "Next", retry: "Retry",
};

const ru: SellerParticipationMessages = {
  navLabel: "Запросы на участие",
  title: "Запросы на участие",
  subtitle: "Кампании, к участию в которых приглашён ваш магазин.",
  sourceLive: "",
  sourceLoading: "Загрузка",
  sourceError: "Информация недоступна",
  requestCount: n => `${n} запросов`,
  filterAll: "Все", filterPending: "Ожидают ответа", filterAccepted: "Принято",
  filterDeclined: "Отклонено", filterExpired: "Срок истёк", filterSuperseded: "Заменено",
  empty: "Нет запросов на участие",
  emptyDetail: "После утверждения кампании запрос появится здесь.",
  loadFailed: "Не удалось загрузить запросы.",
  denied: "Доступ запрещён",
  deniedDetail: "Запрос не найден или относится к другому продавцу.",
  backToList: "К списку",
  deadline: "Срок ответа", effectiveRange: "Период кампании", roles: "Роли",
  status: "Статус", createdAt: "Отправлено", respondedAt: "Ответ",
  accept: "Подтвердить участие", decline: "Отказаться", submitting: "Сохранение…",
  respondFailed: "Не удалось сохранить ответ.",
  notOpenNotice: "Срок ответа истёк или запрос больше недоступен для ответа.",
  readOnlyNotice: "Запрос доступен только для чтения.",
  letterHeading: "Письмо о приглашении к участию",
  termsUnavailable: "Финансовые условия, льготы и товары ещё не указаны. Подтверждение участия недоступно до их заполнения.",
  statusPending: "Ожидает вашего ответа", roleSelling: "Продавец товара", roleGiftSupplier: "Поставщик подарка",
  previous: "Назад", next: "Далее", retry: "Повторить",
};

const resources: Readonly<Record<string, SellerParticipationMessages>> = { fa, en, ru };

/** The registry's culture selects copy; unsupported resource languages use the standard fallback. */
export function sellerParticipationMessagesFor(culture: string): SellerParticipationMessages {
  try { return resources[new Intl.Locale(culture).language] ?? en; }
  catch { return en; }
}

export function sellerParticipationStatusLabel(status: string, culture: string): string {
  const m = sellerParticipationMessagesFor(culture);
  switch (status) {
    case "pending": return m.statusPending;
    case "accepted": return m.filterAccepted;
    case "declined": return m.filterDeclined;
    case "expired": return m.filterExpired;
    case "superseded": return m.filterSuperseded;
    default: return "—";
  }
}

export function sellerParticipationRoleLabel(role: string, culture: string): string {
  const m = sellerParticipationMessagesFor(culture);
  switch (role) {
    case "selling": return m.roleSelling;
    case "gift-supplier": return m.roleGiftSupplier;
    default: return "—";
  }
}

/** Absolute deadlines display the registry calendar AND local time/offset, not only a calendar day. */
export function formatSellerParticipationDate(
  value: string | null | undefined,
  locale: Pick<RegistryLocaleDefinition, "culture" | "calendar">,
  includeTime = false,
): string {
  if (!value) return "—";
  const date = new Date(value);
  if (!Number.isFinite(date.getTime())) return "—";
  return new Intl.DateTimeFormat(locale.culture, {
    calendar: locale.calendar === "jalali" ? "persian" : "gregory",
    year: "numeric", month: "2-digit", day: "2-digit",
    ...(includeTime ? { hour: "2-digit", minute: "2-digit", timeZoneName: "short" } as const : {}),
  }).format(date);
}
