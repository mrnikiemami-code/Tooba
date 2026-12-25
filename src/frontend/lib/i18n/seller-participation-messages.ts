import { resolvePromotionResources } from "./promotion-resource-resolver.ts";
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
  filterExcluded: string;
  statusExcluded: string;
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
  termsHeading: string;
  termsStaleNotice: string;
  termsRevision: string;
  termsCurrency: string;
  termsLifecycle: string;
  termsBenefits: string;
  termsFunding: string;
  termsLimits: string;
  termsItemScope: string;
  termsConditions: string;
  termsConditionsAllItems: string;
  termsConditionAll: string;
  termsConditionAny: string;
  termsConditionNot: string;
  termsConditionRule: string;
  termsConditionMembers: string;
  termsScopeSellerRelevant: string;
  termsScopeAuthoredPage: string;
  termsConditionIncluded: string;
  termsConditionExcluded: string;
  termsConditionIncludeDescendants: string;
  termsConditionProductQuantity: string;
  termsConditionSalePrice: string;
  termsConditionProductIdentity: string;
  termsConditionMissing: string;
  termsOperatorGt: string;
  termsOperatorGte: string;
  termsOperatorLt: string;
  termsOperatorLte: string;
  termsOperatorBetween: string;
  termsOperatorIn: string;
  termsOperatorNotIn: string;
  termsOperatorEq: string;
  termsOperatorNeq: string;
  termsOperatorAllOf: string;
  termsPercent: string;
  termsAmount: string;
  termsQuantity: string;
  termsFrom: string;
  termsTo: string;
  termsFamilyPercentageOff: string;
  termsFamilyFixedAmountOff: string;
  termsFamilySetPrice: string;
  termsFamilyGiftProduct: string;
  termsFamilyGiftBundle: string;
  termsFamilyGiftChoice: string;
  termsFamilyShippingDiscount: string;
  termsFamilyCashback: string;
  termsFamilyLoyaltyPoints: string;
  termsFormSingle: string;
  termsFormTiered: string;
  termsTierBasisQuantity: string;
  termsTierBasisSpend: string;
  termsTierModeFinal: string;
  termsTierModeCumulative: string;
  termsFixedTotal: string;
  termsFixedPerUnit: string;
  termsFixedRepeatingCombination: string;
  termsBundlePrice: string;
  termsChooseCount: string;
  termsGiftOffer: string;
  termsGiftBundle: string;
  termsSpecialPrice: string;
  termsCombinationItem: string;
  termsShippingFree: string;
  termsShippingPercentage: string;
  termsShippingFixed: string;
  termsShippingScopeSelected: string;
  termsShippingScopeAll: string;
  termsShippingMethods: string;
  termsCaps: string;
  termsCapAmount: string;
  termsMinorUnits: string;
  termsMoneyCap: string;
  termsQuantityCap: string;
  termsPointsCap: string;
  termsCountCap: string;
  termsUnlimited: string;
  termsItemsMatrix: string;
  termsQuantityPrecision: string;
  termsComponents: string;
  termsTierGifts: string;
  termsTierCaps: string;
  termsAggregateCap: string;
  termsCreditPercentage: string;
  termsCreditFixed: string;
  termsCreditExpiryDays: string;
  termsLoyaltyFixed: string;
  termsLoyaltyPerSpend: string;
  termsLoyaltyIncrement: string;
  termsLoyaltyPointsPerIncrement: string;
  termsLoyaltyPoints: string;
  termsPlanDefault: string;
  termsPlanOverride: string;
  termsPlanModePlatform: string;
  termsPlanModeSeller: string;
  termsPlanModePartner: string;
  termsPlanModeShared: string;
  termsPartyPlatform: string;
  termsPartySeller: string;
  termsPartyPartner: string;
  termsShare: string;
  termsBudgetLimited: string;
  termsBudgetUnlimited: string;
  termsBudgetCap: string;
  termsMaxOrders: string;
  termsMaxUsesPerCustomer: string;
  termsPeriod: string;
  termsPeriodCampaign: string;
  termsPeriodDay: string;
  termsPeriodWeek: string;
  termsPeriodMonth: string;
  termsMaxPerOrder: string;
  termsClaimAuto: string;
  termsClaimCode: string;
  termsCouponCode: string;
  termsFunderLimits: string;
  termsScopeOffer: string;
  termsScopeBundle: string;
  termsScopeProduct: string;
  termsScopeVariant: string;
  termsScopeBrand: string;
  termsScopeCategory: string;
  termsScopeSeller: string;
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
  filterExcluded: "مستثنا‌شده",
  statusExcluded: "مستثنا‌شده",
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
  termsHeading: "شرایط قطعی و تغییرناپذیر مشارکت",
  termsStaleNotice: "شرایط نمایش‌داده‌شده با نسخهٔ فعلی کمپین هم‌خوان نیست و تأیید مشارکت بر پایهٔ آن مجاز نیست.",
  termsRevision: "نسخهٔ قرارداد",
  termsCurrency: "ارز",
  termsLifecycle: "وضعیت نسخه",
  termsBenefits: "مزایا",
  termsFunding: "تقسیم هزینه",
  termsLimits: "سقف‌ها و محدودیت‌ها",
  termsItemScope: "کالاها و آیتم‌های مشمول",
  termsConditions: "شرایط شمول کالاها",
  termsConditionsAllItems: "همهٔ کالاهای واجد شرایط کمپین مشمول هستند.",
  termsConditionAll: "همهٔ شرایط زیر باید برقرار باشد (و)",
  termsConditionAny: "حداقل یکی از شرایط زیر باید برقرار باشد (یا)",
  termsConditionNot: "شرط زیر نباید برقرار باشد (نه)",
  termsConditionRule: "شرط",
  termsConditionMembers: "تعداد اعضا",
  termsScopeSellerRelevant: "اعضای مرتبط با فروشنده در حال حاضر",
  termsScopeAuthoredPage: "صفحهٔ دامنهٔ ثبت‌شده قرارداد",
  termsConditionIncluded: "مشمول",
  termsConditionExcluded: "غیرمشمول",
  termsConditionIncludeDescendants: "شامل زیرمجموعه‌ها",
  termsConditionProductQuantity: "حداقل تعداد هر کالا",
  termsConditionSalePrice: "قیمت فروش",
  termsConditionProductIdentity: "نام کالا در نامه ثبت نشده است",
  termsConditionMissing: "جزئیات شرط ناقص یا در دسترس نیست؛ تأیید مجاز نیست.",
  termsOperatorGt: "بزرگ‌تر از",
  termsOperatorGte: "بزرگ‌تر یا مساوی",
  termsOperatorLt: "کوچک‌تر از",
  termsOperatorLte: "کوچک‌تر یا مساوی",
  termsOperatorBetween: "بین دو مقدار (شامل حدود)",
  termsOperatorIn: "در فهرست",
  termsOperatorNotIn: "خارج از فهرست",
  termsOperatorEq: "برابر",
  termsOperatorNeq: "نابرابر",
  termsOperatorAllOf: "همهٔ موارد",
  termsPercent: "درصد",
  termsAmount: "مبلغ",
  termsQuantity: "تعداد",
  termsFrom: "از",
  termsTo: "تا",
  termsFamilyPercentageOff: "تخفیف درصدی",
  termsFamilyFixedAmountOff: "تخفیف مبلغ ثابت",
  termsFamilySetPrice: "قیمت ویژه",
  termsFamilyGiftProduct: "هدیهٔ کالا",
  termsFamilyGiftBundle: "هدیهٔ بسته",
  termsFamilyGiftChoice: "انتخاب هدیه",
  termsFamilyShippingDiscount: "تخفیف ارسال",
  termsFamilyCashback: "بازگشت نقدی",
  termsFamilyLoyaltyPoints: "امتیاز وفاداری",
  termsFormSingle: "یک‌مرحله‌ای",
  termsFormTiered: "پله‌ای",
  termsTierBasisQuantity: "مبنای پله: تعداد",
  termsTierBasisSpend: "مبنای پله: مبلغ خرید",
  termsTierModeFinal: "محاسبهٔ نهایی",
  termsTierModeCumulative: "محاسبهٔ تجمعی",
  termsFixedTotal: "مبلغ کل",
  termsFixedPerUnit: "به ازای هر واحد",
  termsFixedRepeatingCombination: "ترکیب تکرارشونده",
  termsBundlePrice: "قیمت بسته",
  termsChooseCount: "تعداد قابل انتخاب",
  termsGiftOffer: "پیشنهاد هدیه",
  termsGiftBundle: "بستهٔ هدیه",
  termsSpecialPrice: "قیمت ویژه",
  termsCombinationItem: "کالای ترکیب",
  termsShippingFree: "ارسال رایگان",
  termsShippingPercentage: "درصد تخفیف ارسال",
  termsShippingFixed: "مبلغ ثابت تخفیف ارسال",
  termsShippingScopeSelected: "روش‌های انتخابی",
  termsShippingScopeAll: "همهٔ روش‌ها",
  termsShippingMethods: "روش‌های ارسال",
  termsCaps: "سقف مزیت",
  termsCapAmount: "سقف",
  termsMinorUnits: "واحد خرد ثبت‌شده ارز",
  termsMoneyCap: "سقف مالی",
  termsQuantityCap: "سقف مقدار فیزیکی",
  termsPointsCap: "سقف امتیاز",
  termsCountCap: "سقف تعداد",
  termsUnlimited: "نامحدود",
  termsItemsMatrix: "ماتریس قیمت براساس کالاهای مشمول",
  termsQuantityPrecision: "دقت اعشار مقدار",
  termsComponents: "اجزا",
  termsTierGifts: "هدایای پله",
  termsTierCaps: "سقف پله",
  termsAggregateCap: "سقف تجمیعی",
  termsCreditPercentage: "بازگشت نقدی درصدی",
  termsCreditFixed: "بازگشت نقدی مبلغ ثابت",
  termsCreditExpiryDays: "اعتبار (روز)",
  termsLoyaltyFixed: "امتیاز ثابت",
  termsLoyaltyPerSpend: "امتیاز به ازای مبلغ خرید",
  termsLoyaltyIncrement: "گام مبلغ",
  termsLoyaltyPointsPerIncrement: "امتیاز هر گام",
  termsLoyaltyPoints: "امتیاز",
  termsPlanDefault: "پیش‌فرض کمپین",
  termsPlanOverride: "بازنویسی مزیت",
  termsPlanModePlatform: "پلتفرم",
  termsPlanModeSeller: "فروشنده",
  termsPlanModePartner: "شریک",
  termsPlanModeShared: "مشترک",
  termsPartyPlatform: "پلتفرم",
  termsPartySeller: "فروشنده",
  termsPartyPartner: "شریک",
  termsShare: "سهم",
  termsBudgetLimited: "بودجهٔ محدود",
  termsBudgetUnlimited: "بودجهٔ نامحدود",
  termsBudgetCap: "سقف بودجه",
  termsMaxOrders: "حداکثر سفارش کمپین",
  termsMaxUsesPerCustomer: "حداکثر استفاده هر مشتری",
  termsPeriod: "دورهٔ شمارش",
  termsPeriodCampaign: "کل کمپین",
  termsPeriodDay: "روزانه",
  termsPeriodWeek: "هفتگی",
  termsPeriodMonth: "ماهانه",
  termsMaxPerOrder: "حداکثر مبلغ هر سفارش",
  termsClaimAuto: "اعمال خودکار",
  termsClaimCode: "با کد",
  termsCouponCode: "کد کوپن",
  termsFunderLimits: "سقف تعهد تأمین‌کنندگان",
  termsScopeOffer: "پیشنهاد",
  termsScopeBundle: "نسخهٔ بسته",
  termsScopeProduct: "کالا",
  termsScopeVariant: "تنوع",
  termsScopeBrand: "برند",
  termsScopeCategory: "دسته",
  termsScopeSeller: "فروشنده",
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
  filterExcluded: "Excluded",
  statusExcluded: "Excluded",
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
  termsHeading: "Immutable participation terms",
  termsStaleNotice: "The terms shown no longer match the current campaign revision, so acceptance based on them is not allowed.",
  termsRevision: "Contract revision",
  termsCurrency: "Currency",
  termsLifecycle: "Revision state",
  termsBenefits: "Benefits",
  termsFunding: "Funding split",
  termsLimits: "Limits and caps",
  termsItemScope: "Applicable items",
  termsConditions: "Item eligibility conditions",
  termsConditionsAllItems: "All eligible items in the campaign are included.",
  termsConditionAll: "All of the following conditions must match (AND)",
  termsConditionAny: "At least one of the following conditions must match (OR)",
  termsConditionNot: "The following condition must not match (NOT)",
  termsConditionRule: "Condition",
  termsConditionMembers: "Member count",
  termsScopeSellerRelevant: "Currently relevant to this seller",
  termsScopeAuthoredPage: "Authored contract scope page",
  termsConditionIncluded: "Included",
  termsConditionExcluded: "Excluded",
  termsConditionIncludeDescendants: "Includes descendants",
  termsConditionProductQuantity: "Minimum quantity per product",
  termsConditionSalePrice: "Sale price",
  termsConditionProductIdentity: "Product name not recorded in letter",
  termsConditionMissing: "Condition details are incomplete or unavailable; acceptance is blocked.",
  termsOperatorGt: "Greater than",
  termsOperatorGte: "At least",
  termsOperatorLt: "Less than",
  termsOperatorLte: "At most",
  termsOperatorBetween: "Between (inclusive)",
  termsOperatorIn: "In list",
  termsOperatorNotIn: "Not in list",
  termsOperatorEq: "Equals",
  termsOperatorNeq: "Not equal",
  termsOperatorAllOf: "All of",
  termsPercent: "Percent",
  termsAmount: "Amount",
  termsQuantity: "Quantity",
  termsFrom: "From",
  termsTo: "To",
  termsFamilyPercentageOff: "Percentage discount",
  termsFamilyFixedAmountOff: "Fixed amount discount",
  termsFamilySetPrice: "Special price",
  termsFamilyGiftProduct: "Product gift",
  termsFamilyGiftBundle: "Bundle gift",
  termsFamilyGiftChoice: "Gift choice",
  termsFamilyShippingDiscount: "Shipping discount",
  termsFamilyCashback: "Cashback",
  termsFamilyLoyaltyPoints: "Loyalty points",
  termsFormSingle: "Single",
  termsFormTiered: "Tiered",
  termsTierBasisQuantity: "Tier basis: quantity",
  termsTierBasisSpend: "Tier basis: spend",
  termsTierModeFinal: "Final",
  termsTierModeCumulative: "Cumulative",
  termsFixedTotal: "Total amount",
  termsFixedPerUnit: "Per unit",
  termsFixedRepeatingCombination: "Repeating combination",
  termsBundlePrice: "Bundle price",
  termsChooseCount: "Choose count",
  termsGiftOffer: "Gift offer",
  termsGiftBundle: "Gift bundle",
  termsSpecialPrice: "Special price",
  termsCombinationItem: "Combination item",
  termsShippingFree: "Free shipping",
  termsShippingPercentage: "Shipping percentage discount",
  termsShippingFixed: "Shipping fixed discount",
  termsShippingScopeSelected: "Selected methods",
  termsShippingScopeAll: "All methods",
  termsShippingMethods: "Shipping methods",
  termsCaps: "Benefit caps",
  termsCapAmount: "Cap",
  termsMinorUnits: "stored minor units",
  termsMoneyCap: "Monetary cap",
  termsQuantityCap: "Physical quantity cap",
  termsPointsCap: "Points cap",
  termsCountCap: "Count cap",
  termsUnlimited: "Unlimited",
  termsItemsMatrix: "Price matrix bound to eligible items",
  termsQuantityPrecision: "Quantity decimal precision",
  termsComponents: "Components",
  termsTierGifts: "Tier gifts",
  termsTierCaps: "Tier caps",
  termsAggregateCap: "Aggregate cap",
  termsCreditPercentage: "Percentage cashback",
  termsCreditFixed: "Fixed cashback",
  termsCreditExpiryDays: "Validity (days)",
  termsLoyaltyFixed: "Fixed points",
  termsLoyaltyPerSpend: "Points per spend",
  termsLoyaltyIncrement: "Spend increment",
  termsLoyaltyPointsPerIncrement: "Points per increment",
  termsLoyaltyPoints: "Points",
  termsPlanDefault: "Campaign default",
  termsPlanOverride: "Benefit override",
  termsPlanModePlatform: "Platform",
  termsPlanModeSeller: "Seller",
  termsPlanModePartner: "Partner",
  termsPlanModeShared: "Shared",
  termsPartyPlatform: "Platform",
  termsPartySeller: "Seller",
  termsPartyPartner: "Partner",
  termsShare: "Share",
  termsBudgetLimited: "Limited budget",
  termsBudgetUnlimited: "Unlimited budget",
  termsBudgetCap: "Budget cap",
  termsMaxOrders: "Max campaign orders",
  termsMaxUsesPerCustomer: "Max uses per customer",
  termsPeriod: "Count period",
  termsPeriodCampaign: "Whole campaign",
  termsPeriodDay: "Daily",
  termsPeriodWeek: "Weekly",
  termsPeriodMonth: "Monthly",
  termsMaxPerOrder: "Max amount per order",
  termsClaimAuto: "Automatic",
  termsClaimCode: "With code",
  termsCouponCode: "Coupon code",
  termsFunderLimits: "Funder commitment caps",
  termsScopeOffer: "Offer",
  termsScopeBundle: "Bundle revision",
  termsScopeProduct: "Product",
  termsScopeVariant: "Variant",
  termsScopeBrand: "Brand",
  termsScopeCategory: "Category",
  termsScopeSeller: "Seller",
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
  filterExcluded: "Исключено", statusExcluded: "Исключено",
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
  termsHeading: "Неизменяемые условия участия",
  termsStaleNotice: "Показанные условия не совпадают с текущей редакцией кампании, поэтому подтверждение по ним недоступно.",
  termsRevision: "Редакция договора",
  termsCurrency: "Валюта",
  termsLifecycle: "Состояние редакции",
  termsBenefits: "Льготы",
  termsFunding: "Распределение расходов",
  termsLimits: "Лимиты и ограничения",
  termsItemScope: "Применимые товары",
  termsConditions: "Условия включения товаров",
  termsConditionsAllItems: "Включены все подходящие товары кампании.",
  termsConditionAll: "Все перечисленные условия должны выполняться (И)",
  termsConditionAny: "Должно выполняться хотя бы одно из условий (ИЛИ)",
  termsConditionNot: "Следующее условие не должно выполняться (НЕ)",
  termsConditionRule: "Условие",
  termsConditionMembers: "Число участников",
  termsScopeSellerRelevant: "Актуальные для этого продавца",
  termsScopeAuthoredPage: "Страница зафиксированной области договора",
  termsConditionIncluded: "Включено",
  termsConditionExcluded: "Исключено",
  termsConditionIncludeDescendants: "Включая подкатегории",
  termsConditionProductQuantity: "Минимальное количество каждого товара",
  termsConditionSalePrice: "Цена продажи",
  termsConditionProductIdentity: "Название товара не записано в письме",
  termsConditionMissing: "Условия неполны или недоступны; принятие заблокировано.",
  termsOperatorGt: "Больше",
  termsOperatorGte: "Не меньше",
  termsOperatorLt: "Меньше",
  termsOperatorLte: "Не больше",
  termsOperatorBetween: "Между (включительно)",
  termsOperatorIn: "В списке",
  termsOperatorNotIn: "Не в списке",
  termsOperatorEq: "Равно",
  termsOperatorNeq: "Не равно",
  termsOperatorAllOf: "Все из",
  termsPercent: "Процент",
  termsAmount: "Сумма",
  termsQuantity: "Количество",
  termsFrom: "От",
  termsTo: "До",
  termsFamilyPercentageOff: "Процентная скидка",
  termsFamilyFixedAmountOff: "Фиксированная скидка",
  termsFamilySetPrice: "Специальная цена",
  termsFamilyGiftProduct: "Подарок-товар",
  termsFamilyGiftBundle: "Подарок-набор",
  termsFamilyGiftChoice: "Выбор подарка",
  termsFamilyShippingDiscount: "Скидка на доставку",
  termsFamilyCashback: "Кешбэк",
  termsFamilyLoyaltyPoints: "Баллы лояльности",
  termsFormSingle: "Однократная",
  termsFormTiered: "Ступенчатая",
  termsTierBasisQuantity: "Основа ступени: количество",
  termsTierBasisSpend: "Основа ступени: сумма покупки",
  termsTierModeFinal: "Итоговая",
  termsTierModeCumulative: "Накопительная",
  termsFixedTotal: "Общая сумма",
  termsFixedPerUnit: "За единицу",
  termsFixedRepeatingCombination: "Повторяющаяся комбинация",
  termsBundlePrice: "Цена набора",
  termsChooseCount: "Количество для выбора",
  termsGiftOffer: "Подарочное предложение",
  termsGiftBundle: "Подарочный набор",
  termsSpecialPrice: "Специальная цена",
  termsCombinationItem: "Товар комбинации",
  termsShippingFree: "Бесплатная доставка",
  termsShippingPercentage: "Процент скидки на доставку",
  termsShippingFixed: "Фиксированная скидка на доставку",
  termsShippingScopeSelected: "Выбранные способы",
  termsShippingScopeAll: "Все способы",
  termsShippingMethods: "Способы доставки",
  termsCaps: "Лимиты льготы",
  termsCapAmount: "Лимит",
  termsMinorUnits: "сохранённые минимальные единицы валюты",
  termsMoneyCap: "Денежный лимит",
  termsQuantityCap: "Лимит количества",
  termsPointsCap: "Лимит баллов",
  termsCountCap: "Лимит числа",
  termsUnlimited: "Без ограничений",
  termsItemsMatrix: "Матрица цен для подходящих товаров",
  termsQuantityPrecision: "Точность количества",
  termsComponents: "Компоненты",
  termsTierGifts: "Подарки ступени",
  termsTierCaps: "Лимиты ступени",
  termsAggregateCap: "Совокупный лимит",
  termsCreditPercentage: "Процентный кешбэк",
  termsCreditFixed: "Фиксированный кешбэк",
  termsCreditExpiryDays: "Срок действия (дней)",
  termsLoyaltyFixed: "Фиксированные баллы",
  termsLoyaltyPerSpend: "Баллы за сумму покупки",
  termsLoyaltyIncrement: "Шаг суммы",
  termsLoyaltyPointsPerIncrement: "Баллов за шаг",
  termsLoyaltyPoints: "Баллы",
  termsPlanDefault: "По умолчанию для кампании",
  termsPlanOverride: "Переопределение льготы",
  termsPlanModePlatform: "Платформа",
  termsPlanModeSeller: "Продавец",
  termsPlanModePartner: "Партнёр",
  termsPlanModeShared: "Совместно",
  termsPartyPlatform: "Платформа",
  termsPartySeller: "Продавец",
  termsPartyPartner: "Партнёр",
  termsShare: "Доля",
  termsBudgetLimited: "Ограниченный бюджет",
  termsBudgetUnlimited: "Неограниченный бюджет",
  termsBudgetCap: "Лимит бюджета",
  termsMaxOrders: "Макс. заказов кампании",
  termsMaxUsesPerCustomer: "Макс. использований на клиента",
  termsPeriod: "Период подсчёта",
  termsPeriodCampaign: "Вся кампания",
  termsPeriodDay: "Ежедневно",
  termsPeriodWeek: "Еженедельно",
  termsPeriodMonth: "Ежемесячно",
  termsMaxPerOrder: "Макс. сумма на заказ",
  termsClaimAuto: "Автоматически",
  termsClaimCode: "По коду",
  termsCouponCode: "Код купона",
  termsFunderLimits: "Лимиты обязательств финансистов",
  termsScopeOffer: "Предложение",
  termsScopeBundle: "Редакция набора",
  termsScopeProduct: "Товар",
  termsScopeVariant: "Вариант",
  termsScopeBrand: "Бренд",
  termsScopeCategory: "Категория",
  termsScopeSeller: "Продавец",
  statusPending: "Ожидает вашего ответа", roleSelling: "Продавец товара", roleGiftSupplier: "Поставщик подарка",
  previous: "Назад", next: "Далее", retry: "Повторить",
};

const resources: Readonly<Record<string, SellerParticipationMessages>> = { fa, en, ru };

/** The registry's culture selects copy; unsupported resource languages use the standard fallback. */
export function sellerParticipationMessagesFor(culture: string): SellerParticipationMessages {
  return resolvePromotionResources(culture, "participation", resources, en);
}

export function sellerParticipationStatusLabel(status: string, culture: string): string {
  const m = sellerParticipationMessagesFor(culture);
  switch (status) {
    case "pending": return m.statusPending;
    case "accepted": return m.filterAccepted;
    case "declined": return m.filterDeclined;
    case "expired": return m.filterExpired;
    case "superseded": return m.filterSuperseded;
    case "excluded": return m.statusExcluded;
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

/** Exact minor-unit display using the frozen scale; never infer scale from browser currency tables. */
export function formatSellerParticipationMinor(value: number | null | undefined, currency: string,
  culture: string, scale: number | null = null): string {
  if (value == null) return "—";
  const m = sellerParticipationMessagesFor(culture);
  if (!Number.isSafeInteger(value) || value < 0) return m.termsConditionMissing;
  if (scale === null || !Number.isSafeInteger(scale) || scale < 0 || scale > 4)
    return `${value.toLocaleString(culture)} ${currency} (${m.termsMinorUnits})`;
  if (scale === 0) return `${value.toLocaleString(culture)} ${currency}`;
  const digits = String(value).padStart(scale + 1, "0");
  const whole = Number(digits.slice(0, -scale));
  const digitFormat = new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 0 });
  const decimal = new Intl.NumberFormat(culture, { minimumFractionDigits: 1 })
    .formatToParts(1.1).find(part => part.type === "decimal")?.value ?? ".";
  const fraction = [...digits.slice(-scale)].map(digit => digitFormat.format(Number(digit))).join("");
  return `${whole.toLocaleString(culture)}${decimal}${fraction} ${currency}`;
}
