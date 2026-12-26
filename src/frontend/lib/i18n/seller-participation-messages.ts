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
  giftReplacementHeading: string;
  giftReplacementIntro: string;
  giftReplacementNotAllowed: string;
  giftReplacementSelectRow: string;
  giftReplacementOriginal: string;
  giftReplacementProposed: string;
  giftReplacementChooseKind: string;
  giftReplacementKindOffer: string;
  giftReplacementKindBundle: string;
  giftReplacementPickOffer: string;
  giftReplacementPickBundle: string;
  giftReplacementChange: string;
  giftReplacementItem: string;
  giftReplacementUnitPrice: string;
  giftReplacementTotal: string;
  giftReplacementCustomerCharge: string;
  giftReplacementShares: string;
  giftReplacementDeadline: string;
  giftReplacementGetQuote: string;
  giftReplacementQuoting: string;
  giftReplacementQuoteFailed: string;
  giftReplacementAgree: string;
  giftReplacementSubmit: string;
  giftReplacementSubmitting: string;
  giftReplacementSubmitFailed: string;
  giftReplacementPending: string;
  giftReplacementPendingNotice: string;
  giftReplacementWithdraw: string;
  giftReplacementWithdrawFailed: string;
  giftReplacementStatusPending: string;
  giftReplacementStatusApproved: string;
  giftReplacementStatusRejected: string;
  giftReplacementStatusWithdrawn: string;
  giftReplacementStatusInvalidated: string;
  giftReplacementHistory: string;
  giftReplacementEffective: string;
  giftReplacementEffectiveNote: string;
  giftReplacementNoRows: string;
  giftReplacementOfferRequired: string;
  giftReplacementBundleRequired: string;
  giftReplacementStale: string;
  giftReplacementNotEligible: string;
  giftReplacementConditionalNote: string;
  giftReplacementQuantity: string;
  giftReplacementProposalVersion: string;
  giftReplacementNoHistory: string;
  giftReplacementPriceUnavailable: string;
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
  giftReplacementHeading: "پیشنهاد هدیهٔ جایگزین",
  giftReplacementIntro: "می‌توانید یکی از هدایای خود در این نامه را با کالا یا بستهٔ واجد شرایط خودتان جایگزین کنید. شرایط دیگر کمپین ثابت می‌ماند و اعمال تغییر فقط با تأیید مدیر است.",
  giftReplacementNotAllowed: "اجازهٔ پیشنهاد هدیهٔ جایگزین برای این کمپین فعال نیست.",
  giftReplacementSelectRow: "هدیهٔ قابل جایگزینی",
  giftReplacementOriginal: "هدیهٔ فعلی",
  giftReplacementProposed: "هدیهٔ پیشنهادی",
  giftReplacementChooseKind: "نوع جایگزین",
  giftReplacementKindOffer: "کالا (Offer)",
  giftReplacementKindBundle: "بسته (Bundle)",
  giftReplacementPickOffer: "انتخاب کالای واجد شرایط شما",
  giftReplacementPickBundle: "انتخاب بستهٔ واجد شرایط شما",
  giftReplacementChange: "تغییر",
  giftReplacementItem: "آیتم",
  giftReplacementUnitPrice: "قیمت واحد",
  giftReplacementTotal: "مبلغ کل",
  giftReplacementCustomerCharge: "مبلغ پرداختی مشتری",
  giftReplacementShares: "سهم تأمین هزینه",
  giftReplacementDeadline: "مهلت پاسخ",
  giftReplacementGetQuote: "محاسبه و نمایش شرایط جایگزینی",
  giftReplacementQuoting: "در حال محاسبه…",
  giftReplacementQuoteFailed: "محاسبهٔ شرایط جایگزینی ممکن نشد. کالا و مقادیر را دوباره بررسی کنید.",
  giftReplacementAgree: "با شرایط دقیق جایگزینی نمایش‌داده‌شده، مشروط به تأیید مدیر، موافقم.",
  giftReplacementSubmit: "ثبت پیشنهاد جایگزینی",
  giftReplacementSubmitting: "در حال ثبت…",
  giftReplacementSubmitFailed: "ثبت پیشنهاد جایگزینی ناموفق بود.",
  giftReplacementPending: "در انتظار بررسی مدیر",
  giftReplacementPendingNotice: "تا زمان تصمیم مدیر دربارهٔ پیشنهاد جایگزینی، تأیید عادی مشارکت مسدود است. رد مشارکت نیز پیشنهاد در انتظار را باطل می‌کند.",
  giftReplacementWithdraw: "پس‌گرفتن پیشنهاد",
  giftReplacementWithdrawFailed: "پس‌گرفتن پیشنهاد ناموفق بود.",
  giftReplacementStatusPending: "در انتظار بررسی مدیر",
  giftReplacementStatusApproved: "تأییدشده توسط مدیر",
  giftReplacementStatusRejected: "ردشده توسط مدیر",
  giftReplacementStatusWithdrawn: "پس‌گرفته‌شده",
  giftReplacementStatusInvalidated: "باطل‌شده",
  giftReplacementHistory: "تاریخچهٔ پیشنهادهای جایگزینی",
  giftReplacementEffective: "جایگزینی تأییدشده و نافذ",
  giftReplacementEffectiveNote: "شرایط زیر برای همین فروشنده اعمال شده است؛ شرایط اصلی و سایر فروشندگان تغییر نکرده است.",
  giftReplacementNoRows: "برای این نامه هدیهٔ قابل جایگزینی وجود ندارد.",
  giftReplacementOfferRequired: "کالای جایگزین را انتخاب کنید.",
  giftReplacementBundleRequired: "بستهٔ جایگزین را انتخاب کنید.",
  giftReplacementStale: "شرایط جایگزینی تغییر کرده است. شرایط را دوباره محاسبه و بررسی کنید.",
  giftReplacementNotEligible: "امکان پیشنهاد هدیهٔ جایگزین برای این نامه وجود ندارد.",
  giftReplacementConditionalNote: "در صورت رد پیشنهاد توسط مدیر، نامه با شرایط اصلی و بدون پاسخ بازمی‌گردد.",
  giftReplacementQuantity: "تعداد",
  giftReplacementProposalVersion: "نسخهٔ پیشنهاد",
  giftReplacementNoHistory: "هنوز پیشنهادی ثبت نشده است.",
  giftReplacementPriceUnavailable: "مبلغ این بخش در دسترس نیست.",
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
  giftReplacementHeading: "Propose a replacement gift",
  giftReplacementIntro: "You can replace one of your gift rows in this letter with your own eligible Offer or Bundle. All other campaign terms stay fixed and the change applies only after administrator approval.",
  giftReplacementNotAllowed: "Seller gift replacement is not enabled for this campaign.",
  giftReplacementSelectRow: "Gift row to replace",
  giftReplacementOriginal: "Current gift",
  giftReplacementProposed: "Proposed gift",
  giftReplacementChooseKind: "Replacement type",
  giftReplacementKindOffer: "Offer",
  giftReplacementKindBundle: "Bundle",
  giftReplacementPickOffer: "Choose your eligible Offer",
  giftReplacementPickBundle: "Choose your eligible Bundle",
  giftReplacementChange: "Change",
  giftReplacementItem: "Item",
  giftReplacementUnitPrice: "Unit price",
  giftReplacementTotal: "Total amount",
  giftReplacementCustomerCharge: "Customer charge",
  giftReplacementShares: "Funding shares",
  giftReplacementDeadline: "Response deadline",
  giftReplacementGetQuote: "Review replacement terms",
  giftReplacementQuoting: "Calculating…",
  giftReplacementQuoteFailed: "Replacement terms could not be calculated. Check the selected item and try again.",
  giftReplacementAgree: "I agree to these exact replacement terms, conditional on administrator approval.",
  giftReplacementSubmit: "Submit replacement proposal",
  giftReplacementSubmitting: "Submitting…",
  giftReplacementSubmitFailed: "Submitting the replacement proposal failed.",
  giftReplacementPending: "Pending administrator review",
  giftReplacementPendingNotice: "Ordinary acceptance is blocked while your replacement proposal is pending. Declining participation also invalidates the pending proposal.",
  giftReplacementWithdraw: "Withdraw proposal",
  giftReplacementWithdrawFailed: "Withdrawing the proposal failed.",
  giftReplacementStatusPending: "Pending administrator review",
  giftReplacementStatusApproved: "Approved by administrator",
  giftReplacementStatusRejected: "Rejected by administrator",
  giftReplacementStatusWithdrawn: "Withdrawn",
  giftReplacementStatusInvalidated: "Invalidated",
  giftReplacementHistory: "Replacement proposal history",
  giftReplacementEffective: "Effective approved replacement",
  giftReplacementEffectiveNote: "These terms apply to this seller only; the original terms and other sellers are unchanged.",
  giftReplacementNoRows: "No replaceable gift rows are available for this letter.",
  giftReplacementOfferRequired: "Choose your replacement Offer.",
  giftReplacementBundleRequired: "Choose your replacement Bundle.",
  giftReplacementStale: "Replacement terms changed. Review the terms again before submitting.",
  giftReplacementNotEligible: "Gift replacement is not available for this letter.",
  giftReplacementConditionalNote: "If the administrator rejects this proposal, the letter returns to its original terms and remains unanswered.",
  giftReplacementQuantity: "Quantity",
  giftReplacementProposalVersion: "Proposal version",
  giftReplacementNoHistory: "No proposal has been submitted yet.",
  giftReplacementPriceUnavailable: "Amount is unavailable.",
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
  giftReplacementHeading: "Предложить замену подарка",
  giftReplacementIntro: "Вы можете заменить одну из своих строк подарка в этом письме на подходящий собственный товар или набор. Остальные условия кампании не меняются, а замена применяется только после одобрения администратора.",
  giftReplacementNotAllowed: "Замена подарка продавцом для этой кампании не включена.",
  giftReplacementSelectRow: "Строка подарка для замены",
  giftReplacementOriginal: "Текущий подарок",
  giftReplacementProposed: "Предлагаемый подарок",
  giftReplacementChooseKind: "Тип замены",
  giftReplacementKindOffer: "Товар (Offer)",
  giftReplacementKindBundle: "Набор (Bundle)",
  giftReplacementPickOffer: "Выберите подходящий товар",
  giftReplacementPickBundle: "Выберите подходящий набор",
  giftReplacementChange: "Изменить",
  giftReplacementItem: "Позиция",
  giftReplacementUnitPrice: "Цена за единицу",
  giftReplacementTotal: "Общая сумма",
  giftReplacementCustomerCharge: "Оплата покупателя",
  giftReplacementShares: "Доли финансирования",
  giftReplacementDeadline: "Срок ответа",
  giftReplacementGetQuote: "Рассчитать условия замены",
  giftReplacementQuoting: "Расчёт…",
  giftReplacementQuoteFailed: "Не удалось рассчитать условия замены. Проверьте выбранный товар и повторите попытку.",
  giftReplacementAgree: "Я согласен с указанными точными условиями замены при условии одобрения администратором.",
  giftReplacementSubmit: "Отправить предложение о замене",
  giftReplacementSubmitting: "Отправка…",
  giftReplacementSubmitFailed: "Не удалось отправить предложение о замене.",
  giftReplacementPending: "Ожидает проверки администратором",
  giftReplacementPendingNotice: "Обычное принятие заблокировано, пока предложение о замене ожидает решения. Отказ от участия также аннулирует ожидающее предложение.",
  giftReplacementWithdraw: "Отозвать предложение",
  giftReplacementWithdrawFailed: "Не удалось отозвать предложение.",
  giftReplacementStatusPending: "Ожидает проверки администратором",
  giftReplacementStatusApproved: "Одобрено администратором",
  giftReplacementStatusRejected: "Отклонено администратором",
  giftReplacementStatusWithdrawn: "Отозвано",
  giftReplacementStatusInvalidated: "Аннулировано",
  giftReplacementHistory: "История предложений о замене",
  giftReplacementEffective: "Действующая одобренная замена",
  giftReplacementEffectiveNote: "Эти условия применяются только к этому продавцу; исходные условия и другие продавцы не изменены.",
  giftReplacementNoRows: "Для этого письма нет строк подарка, доступных для замены.",
  giftReplacementOfferRequired: "Выберите товар для замены.",
  giftReplacementBundleRequired: "Выберите набор для замены.",
  giftReplacementStale: "Условия замены изменились. Повторно рассмотрите условия перед отправкой.",
  giftReplacementNotEligible: "Замена подарка недоступна для этого письма.",
  giftReplacementConditionalNote: "Если администратор отклонит предложение, письмо вернётся к исходным условиям и останется без ответа.",
  giftReplacementQuantity: "Количество",
  giftReplacementProposalVersion: "Версия предложения",
  giftReplacementNoHistory: "Предложения ещё не отправлялись.",
  giftReplacementPriceUnavailable: "Сумма недоступна.",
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
