export interface StorefrontShippingMethod {
  methodCode: string;
  label: string;
  serviceCode: string;
  iconKey: string;
  priceAmount: number;
  leadDays: number;
  isFree: boolean;
  estimationLabel: string;
}

export interface StorefrontDeliveryDateOption {
  value: string;
  label: string;
  subLabel: string;
  isEarliest: boolean;
}

export interface StorefrontDeliveryTimeOption {
  value: string;
  label: string;
}

export interface StorefrontProvinceOption {
  code: string;
  label: string;
  cities: string[];
}

export interface StorefrontShippingGroupView {
  shippingGroupId: string;
  sellerPartyId: string;
  methodCode: string;
  serviceCode: string | null;
  optionCode: string | null;
  methodLabel: string;
  shippingAmount: number;
  currency: string;
  minimumDeliveryDate: string;
  selectedDeliveryDate: string | null;
  selectedDeliveryTimeWindow: string | null;
  leadDays: number;
  lineCount: number;
  /** (135) شناسهٔ واقعی خطوط سبد این گروه برای بازیابی قطعی انتخاب «هر خط». */
  cartLineIds: string[] | null;
  /** (TB-235) شناسهٔ واقعی خطوط سفارش گروه پایدارشده؛ هرگز جای `cartLineIds` نمی‌نشیند. */
  orderLineIds?: string[] | null;
}

export interface StorefrontShippingDraft {
  cartId: string;
  cartVersion: number;
  firstName: string;
  lastName: string;
  recipientName: string;
  contactMobile: string;
  provinceName: string;
  cityName: string;
  postalAddress: string;
  postalCode: string;
  savedAddressId: string | null;
  shippingMethodCode: string;
  shippingMethodLabel: string;
  shippingAmount: number;
  minimumDeliveryDate: string;
  selectedDeliveryDate: string | null;
  selectedDeliveryTimeWindow: string | null;
  customerNote: string | null;
  /** گروه‌های ذخیره‌شدهٔ پایدار؛ در سبد تک‌گروهی/قدیمی خالی است. */
  shippingGroups: StorefrontShippingGroupView[];
  /**
   * TB-237: نسخهٔ واقعی ریشهٔ انتخاب برای CAS بعدی، به‌صورت متن دقیق (بدون `Number`). `null` یعنی
   * هیچ انتخاب capture‌شده‌ای ذخیره نشده است.
   */
  selectionRevision: string | null;
}

/**
 * TB-237: یک گروه capture‌شده برای ثبت. کلید/بازتاب‌ها فقط «مکان‌یابی» همان چیزی است که مشتری دید؛
 * هیچ مالک/مبلغ/صلاحیت/تخفیفی از کلاینت پذیرفته نمی‌شود. `expectedGoodsAmount` برای هر گروه الزامی است
 * (متن اعشاری متعارف، `"0"` صریح قانونی) و سرور آن را با مبلغ authoritative خودش مقایسه می‌کند.
 */
/**
 * TB-237-R1: نام‌های **نوشتاری** همان DTO سرور (`StorefrontCapturedGroupSelection`).
 *
 * نام‌های `Confirmation*` فقط در پاسخ **خواندن** وجود دارند؛ فرستادن آن‌ها به PUT یعنی پنج بازتاب
 * `expected*` خالی می‌رسد و نویسنده با `intent_invalid` رد می‌کند. اینجا فقط کلیدهای bind‌شده هست.
 */
export interface StorefrontCapturedGroupSelectionInput {
  groupKey: string;
  serviceCode: string;
  optionCode: string | null;
  selectedDeliveryDate: string;
  expectedSnapshotId: string;
  expectedSourceRevision: string;
  expectedSelectionVersion: string;
  expectedAreaGroupId: string;
  expectedRateRowId: string;
  expectedGoodsAmount: string;
  /**
   * TB-241: تیک‌های دقیق نوبت انتخاب‌شده از همان پاسخ سرور. فقط «بازشناسی» همان نوبت در تقویم تازه —
   * نه ساعت/پنجره/اعتبار؛ `null` فقط برای روزی با یک نوبت (پنجرهٔ کامل روز) مجاز است.
   */
  selectedSlotStartTicks?: number | null;
  selectedSlotEndTicks?: number | null;
}

export interface StorefrontShippingGroupSelectionInput {
  shippingMethodCode: string;
  cartLineIds: string[];
  serviceCode?: string | null;
  optionCode?: string | null;
  /**
   * TB-150: زمان‌بندی **همین** گروه. سرور آن را در برابر حداقل تاریخ همان گروه اعتبارسنجی می‌کند؛
   * در سبد چندگروهی نبودِ آن fail-closed رد می‌شود (هیچ تاریخی روی همهٔ گروه‌ها کپی نمی‌شود).
   */
  selectedDeliveryDate?: string | null;
  selectedDeliveryTimeWindow?: string | null;
}

/**
 * TB-150: افق زمان‌بندی یک گروه ارسال. تمام مقادیر را سرور محاسبه کرده است (آماده‌سازی فروشندهٔ
 * همان گروه × روزهای حمل همان روش). هیچ تاریخ/پنجره‌ای در کلاینت ساخته یا بین گروه‌ها اشتراک
 * گرفته نمی‌شود. `groupKey` کلید پایدار سرور-مالک مرحلهٔ پیش‌نویس است و `shippingGroupId` پس از
 * نخستین ذخیره ضمیمه می‌شود (شناسهٔ پایدار واقعی گروه).
 */
export interface StorefrontShippingGroupHorizonView {
  groupKey: string;
  shippingGroupId: string | null;
  sellerPartyId: string;
  methodCode: string;
  minimumDeliveryDate: string;
  eligibleDates: StorefrontDeliveryDateOption[];
  eligibleTimeWindows: StorefrontDeliveryTimeOption[];
  selectedDeliveryDate: string | null;
  selectedDeliveryTimeWindow: string | null;
  leadDays: number;
  sellerPreparationDays: number;
}

/**
 * TB-165: روشی که سرور آن را به‌دلیل نبود نرخ‌دهی معتبرِ مالکِ روش از فهرست واجد شرایط خارج کرده
 * است. این ردیف **تنها توضیح** است: نه مبلغ دارد، نه قابل انتخاب است و نه جایگزین `methods`
 * می‌شود. هویت آن در سطح «روش» است (نرخ‌دهی به فروشندهٔ سبد وابسته نیست)، بنابراین به فروشندهٔ
 * همسایه نسبت داده نمی‌شود.
 */
export interface StorefrontShippingUnavailableMethod {
  methodCode: string;
  reasonCode: string;
}

export interface StorefrontShippingProjection {
  cartId: string;
  cartVersion: number;
  currency: string;
  itemCount: number;
  subtotalExclusiveOfTax: number;
  sellerCount: number;
  maxSellerPreparationDays: number;
  methods: StorefrontShippingMethod[];
  groupLineMethods?: Array<{ cartLineId: string; methods: StorefrontShippingMethod[] }> | null;
  selectedMethodCode: string | null;
  selectedShippingAmount: number;
  minimumDeliveryDate: string | null;
  deliveryDates: StorefrontDeliveryDateOption[];
  deliveryTimeWindows: StorefrontDeliveryTimeOption[];
  draft: StorefrontShippingDraft | null;
  revalidationMessage: string | null;
  provinces: StorefrontProvinceOption[];
  /** TB-150: افق مستقل هر جفت (فروشندهٔ سبد × روش واجد شرایط)؛ در سبد تک‌خطی خالی است. */
  shippingGroupHorizons: StorefrontShippingGroupHorizonView[];
  /**
   * TB-165: توضیح روش‌های ردشده توسط نرخ‌دهی مالک روش. پاسخ قدیمی/گیت خاموش این فیلد را ندارد
   * (`null`)؛ در آن حالت دقیقاً رفتار قبلی حفظ می‌شود.
   */
  unavailableMethods: StorefrontShippingUnavailableMethod[] | null;
  /**
   * TB-229: پیش‌نمایش فقط‌خواندنی گروه‌های capture‌شده. `null` یعنی کلید سرور خاموش است و رفتار دقیقاً
   * قبلی است؛ این بخش هیچ روش/قیمتی به `methods` تزریق نمی‌کند و قابل انتخاب/ثبت نیست.
   */
  capturedPreview: StorefrontCapturedPreview | null;
}

/** TB-229-R1: یک تاریخ قابل ارائهٔ capture‌شده با برچسب محلی و بازهٔ همان روز. */
export interface StorefrontCapturedDateSlot {
  value: string;
  label: string;
  subLabel: string;
  intervalText: string | null;
  isEarliest: boolean;
  /**
   * TB-241/251: نوبت‌های همان تاریخ از همان capture.
   * NULL-duration ⇒ سرور دقیقاً یک نوبت پنجرهٔ کامل می‌فرستد؛ مدت پیکربندی‌شده ⇒ فقط نوبت‌های سرور.
   * غایب/تهی/نامعتبر هرگز به ساعت ساختگی تبدیل نمی‌شود (slotsStatus جدا گزارش می‌شود).
   */
  slots: StorefrontCapturedSlot[];
  /** TB-251: نتیجهٔ رمزگشای نوبت‌ها — جدا از طول آرایه تا UI/Continue بی‌صدا نماند. */
  slotsStatus: CapturedSlotsStatus;
}

/** TB-251: وضعیت رمزگشای نوبت‌های یک روز (مالک توضیح/مسدودسازی Continue). */
export type CapturedSlotsStatus = "ok" | "absent" | "empty" | "malformed";

/** TB-241: یک نوبت تحویل همان تاریخ با هویت پایدار و بازهٔ دقیق سرور. */
export interface StorefrontCapturedSlot {
  /** هویت پایدار سرور: `yyyy-MM-dd:startTicks-endTicks` — فقط برای نمایش/رهگیری. */
  slotKey: string;
  opensAt: string;
  closesAt: string;
  startTicks: number;
  endTicks: number;
}

/**
 * TB-229-R1: یک روش پیشنهادی از بازبینی capture‌شدهٔ همان گروه.
 *
 * مبالغ **متن اعشاری دقیق** همان چیزی هستند که سرور فرستاده است؛ هیچ تبدیل `Number`/شناور، گردکردن
 * یا تبدیل ارز روی آن‌ها انجام نمی‌شود. `null` یعنی «نامشخص»، هرگز صفر.
 */
export interface StorefrontCapturedPreviewMethod {
  methodLabel: string;
  serviceCode: string;
  optionCode: string | null;
  freightAmountText: string | null;
  packagingAmountText: string | null;
  payableAtCheckoutAmountText: string | null;
  carrierCollectAmountText: string | null;
  currency: string | null;
  earliestEligibleDate: string | null;
  availableDates: StorefrontCapturedDateSlot[];
  unavailableReason: string | null;
  /**
   * TB-237: هویت تأیید همین روش از همان پاسخ موفق. همه **متن دقیق** سرور هستند و هرگز از `Number`
   * عبور نمی‌کنند؛ فقط بازتاب «همان چیزی که دیدم» برای ثبت است، نه مبنای قیمت/مالکیت.
   */
  confirmationSnapshotId: string | null;
  confirmationSourceRevision: string | null;
  confirmationSelectionVersion: string | null;
  confirmationAreaGroupId: string | null;
  confirmationRateRowId: string | null;
}

/** TB-229-R1: یک گروه ارسال capture‌شده با روش‌ها و تقویم خودش. */
export interface StorefrontCapturedPreviewGroup {
  groupKey: string;
  typeLabel: string | null;
  sellerPartyId: string;
  cartLineIds: string[];
  finalGoodsAmountText: string | null;
  methods: StorefrontCapturedPreviewMethod[];
  unavailableReason: string | null;
}

/**
 * TB-229-R1: پاسخ خواندنی.
 *
 * `null` در سطح projection یعنی کلید سرور خاموش/غایب است و رفتار دقیقاً قبلی است. `state === "untrusted"`
 * یعنی پاسخ **حاضر ولی نامعتبر** است: در این حالت هیچ گروهی نمایش داده نمی‌شود و مسیر قدیمی هم جای آن
 * نمی‌نشیند؛ فقط یک پیام صادقانهٔ «در دسترس نیست» می‌آید.
 */
export interface StorefrontCapturedPreview {
  state: "ok" | "untrusted";
  enabled: boolean;
  currency: string | null;
  groups: StorefrontCapturedPreviewGroup[];
  unavailableReason: string | null;
  /**
   * TB-237: نسخهٔ انتخاب ریشه به‌صورت متن دقیق برای CAS بعدی؛ `null` یعنی هیچ انتخاب ثبت‌شده‌ای نیست
   * (نخستین ذخیره «0» می‌فرستد). هرگز با `Number` خوانده نمی‌شود.
   */
  selectionRevision: string | null;
  /**
   * TB-237-R1: توانایی واقعی همین سرور برای نوشتن انتخاب/ثبت نهایی. فقط برای نمایش صادقانهٔ وضعیت
   * استفاده می‌شود؛ هیچ تصمیم مجوز/اعتبار در مرورگر از آن ساخته نمی‌شود.
   */
  selectionEnabled: boolean;
  checkoutEnabled: boolean;
}

export interface StorefrontShippingSelectionInput {
  firstName: string;
  lastName: string;
  recipientName: string;
  contactMobile: string;
  provinceName: string;
  cityName: string;
  postalAddress: string;
  postalCode: string;
  savedAddressId?: string | null;
  shippingMethodCode: string;
  selectedDeliveryDate: string;
  selectedDeliveryTimeWindow: string;
  customerNote?: string | null;
  /**
   * انتخاب گروهی افزایشی. با ارسال آن، سرور همان گروه‌ها را با CartLineIds واقعی و روش‌های
   * واجد شرایط اعتبارسنجی می‌کند. در سبد تک‌گروهی همان `shippingMethodCode` قدیمی کافی است.
   */
  shippingGroups?: StorefrontShippingGroupSelectionInput[] | null;
  /**
   * TB-237: انتخاب capture‌شدهٔ گروه‌ها؛ همیشه همراه `expectedSelectionRevision` و کوپنِ همان context.
   * هرگز با `shippingGroups` قدیمی مخلوط نمی‌شود.
   */
  capturedGroups?: StorefrontCapturedGroupSelectionInput[] | null;
  /** نسخهٔ انتخاب ریشه به‌صورت متن دقیق؛ «0» یعنی نخستین ذخیره (نبودِ انتخاب قبلی). */
  expectedSelectionRevision?: string | null;
  /** TB-237: قصد کوپنِ همین درخواست؛ تهی/فاصله یعنی بدون کوپن. */
  couponCode?: string | null;
}
