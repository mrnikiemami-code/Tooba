"use client";

import { LocalizedLink as Link } from "../../lib/i18n/LocalizedLink.tsx";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import { useLocale, useLocalizedPath } from "../../lib/i18n/locale-context.tsx";
import { AlertTriangle, Check, ChevronLeft, CreditCard, Edit3, Package, Shield, ShoppingBag, Store, Truck } from "lucide-react";
import { toPersianDigits } from "./storefront-shipping-format.ts";
import { formatOfferAmount } from "./storefront-api.ts";
import { loadStorefrontCart, StorefrontCartApiError, type StorefrontCartLine } from "./storefront-cart-api.ts";
import { StorefrontCheckoutLimitNotice } from "./storefront-checkout-limit-notice.tsx";
import {
  createCustomerAddress,
  listCheckoutSavedAddresses,
  shippingFromCustomerAddress,
  type CustomerAddress,
} from "../customer-panel/customer-address-api.ts";
import {
  loadShippingProjection,
  saveShippingSelection,
  toCustomerShippingMessage,
  type StorefrontProvinceOption,
  type StorefrontShippingGroupSelectionInput,
  type StorefrontShippingMethod,
  type StorefrontShippingProjection,
} from "./storefront-shipping-api.ts";
import { readStoredCouponCode } from "./storefront-checkout-api.ts";
import {
  buildShippingItemGroups,
  isItemGroupingComplete,
  restoreLineMethodSelections,
} from "./storefront-shipping-item-groups.ts";
import { useCheckoutAuthGate } from "./use-checkout-auth-gate.ts";
import {
  loadStorefrontGeographyAreas,
  loadStorefrontGeographyCities,
  loadStorefrontGeographyCountries,
  type StorefrontGeographyPlace,
} from "./storefront-geography-api.ts";
import {
  buildDestinationIdentifiers,
  findCountryByCode,
  matchAreaForLegacyProvince,
  matchCityInArea,
  type GeographyDestinationIdentifiers,
} from "./storefront-shipping-destination-model.ts";
import {
  beginDestinationRefresh,
  canRetryDestinationRefresh,
  completeDestinationRefresh,
  createDestinationRefreshSnapshot,
  createRequestGeneration,
  destinationIdentityKey,
  failDestinationRefresh,
  planDestinationRefresh,
  resolveDestinationPreviewMode,
  shippingResponseIdentityKey,
  type DestinationRefreshSnapshot,
} from "./storefront-shipping-destination-refresh.ts";
import {
  isShippingDateHorizonComplete,
  pickEligibleDeliveryDate,
  pickEligibleDeliveryWindow,
  resolveSingleGroupHorizon,
} from "./storefront-shipping-group-horizon.ts";
import {
  allGroupSchedulesComplete,
  isGroupScheduleComplete,
  mergeGroupSelections,
  resolveGroupSchedules,
  setGroupSelection,
  type StorefrontShippingGroupSelection,
} from "./storefront-shipping-group-schedule.ts";
import { StorefrontShippingGroupCards, type ShippingGroupCard, type StorefrontCapturedGroupChoice, type UnassignedSellerBlock } from "./storefront-shipping-group-cards.tsx";
import {
  buildCapturedSelectionIntent,
  capturedSelectionContextKey,
  fingerprintsForCapturedChoices,
  reconcileCapturedChoicesAgainstPreview,
  resolveCapturedSelectionRevision,
  type CapturedSelectionRoutingIdentity,
} from "./storefront-shipping-captured-selection.ts";
import {
  describeShippingContinueBlocker,
  resolveShippingContinueState,
} from "./storefront-shipping-continue-state.ts";
import { projectCapturedShippingSummary } from "./storefront-shipping-captured-summary.ts";
import {
  formatCapturedFeeRowLabel,
  resolveCapturedRevalidationAdvisory,
} from "./storefront-shipping-captured-revalidation.ts";
import { formatExactAmountText } from "./storefront-shipping-format.ts";
import { StorefrontShippingSingleGroupSection } from "./storefront-shipping-single-group-section.tsx";
import { resolveShippingUnavailableNotices } from "./storefront-shipping-unavailable-methods.ts";
import {
  EMPTY_SHIPPING_ADDRESS,
  StorefrontShippingAddressCards,
  StorefrontShippingNewAddressDialog,
  type ShippingAddressForm,
} from "./storefront-shipping-address-cards.tsx";

type AddressForm = ShippingAddressForm;

const emptyAddress: AddressForm = EMPTY_SHIPPING_ADDRESS;

function composeRecipient(form: Pick<AddressForm, "firstName" | "lastName" | "recipientName">): string {
  const first = form.firstName.trim();
  const last = form.lastName.trim();
  if (first && last) {
    return `${first} ${last}`;
  }
  return form.recipientName.trim();
}

/**
 * مرحلهٔ ارسال Shopeiva با دادهٔ واقعی Host (روش‌ها، قیمت، حداقل تحویل، پیش‌نویس).
 */
export function StorefrontShopeivaShipping() {
  useCheckoutAuthGate("/shipping");
  const router = useRouter();
  const localizePath = useLocalizedPath();
  const locale = useLocale();
  const [projection, setProjection] = useState<StorefrontShippingProjection | null>(null);
  const [address, setAddress] = useState<AddressForm>(emptyAddress);
  const [savedAddresses, setSavedAddresses] = useState<CustomerAddress[] | null>(null);
  const [useSavedAddress, setUseSavedAddress] = useState(false);
  const [showSaved, setShowSaved] = useState(false);
  const [savedAddressId, setSavedAddressId] = useState<string | null>(null);
  const [methodCode, setMethodCode] = useState<string | null>(null);
  /** انتخاب روش هر گروه فروشنده در سبد چندگروهی؛ فقط شناسه‌های واقعی سبد و روش‌های authoritative. */
  const [lineMethodByLine, setLineMethodByLine] = useState<Record<string, string>>({});
  const [cartLines, setCartLines] = useState<StorefrontCartLine[]>([]);
  /** (150) انتخاب تاریخ/بازهٔ **هر گروه جداگانه**؛ کلید = کلید پایدار گروه. */
  const [groupSelections, setGroupSelections] = useState<Record<string, StorefrontShippingGroupSelection>>({});
  /**
   * TB-237: انتخاب روش + تاریخِ مجاز هر گروه capture‌شده، کلید = GroupKey سرور. روش با کلید متعارف
   * سرویس/گزینه **در همان گروه** ذخیره می‌شود تا دو مالک با همان Binding/ترجمه مستقل بمانند.
   */
  const [capturedChoices, setCapturedChoices] = useState<Record<string, StorefrontCapturedGroupChoice>>({});
  /** TB-245-R1: اثرانگشت تأیید سرور در لحظهٔ انتخاب؛ جدا از فیلدهای گیرنده. */
  const [capturedFingerprints, setCapturedFingerprints] = useState<Record<string, string>>({});
  const capturedFingerprintsRef = useRef(capturedFingerprints);
  capturedFingerprintsRef.current = capturedFingerprints;
  const capturedRoutingRef = useRef<CapturedSelectionRoutingIdentity | null>(null);
  /**
   * TB-237-R1: نگهبان همگام ذخیره/کلیک نهایی. `busy` فقط state ری‌اکت است و دو کلیک در یک tick را
   * نمی‌بندد؛ این ref پیش از نخستین `await` بسته و در `finally` آزاد می‌شود.
   */
  const saveInFlightRef = useRef(false);
  /** TB-237-R1: نسخهٔ واقعیِ برگشتی از همان ذخیرهٔ موفق (متن دقیق) برای تحویل به پرداخت. */
  const [, setSavedSelectionRevision] = useState<string | null>(null);
  /**
   * TB-237: قصد کوپنِ همین context. پاک‌کردن صریح در سبد، `null` ذخیره می‌کند و همین‌جا هم «بدون
   * کوپن» است؛ هیچ `value || stored` fallback وجود ندارد.
   */
  const couponIntent = readStoredCouponCode();
  /** همان قصد کوپن برای فراخوانی‌های async طولانی (بدون تغییر هویت در طول یک تازه‌سازی). */
  const readStoredCouponCodeRef = useRef<string | null>(couponIntent);
  readStoredCouponCodeRef.current = couponIntent;
  const [deliveryDate, setDeliveryDate] = useState<string>("");
  const [deliveryTime, setDeliveryTime] = useState<string>("");
  const [notes, setNotes] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [limitCode, setLimitCode] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [showNewDialog, setShowNewDialog] = useState(false);
  const [newAddress, setNewAddress] = useState<AddressForm>(emptyAddress);

  // انتخاب مکانی مبتنی بر Geography: شناسهٔ پایدار کشور و ناحیه‌های اداری از مسیر عمومی خوانده می‌شود.
  // استان نمایشی همان کاتالوگ قدیمی می‌ماند تا `provinceName` (که قیمت/eligibility قدیمی را تعیین
  // می‌کند) دست‌نخورده بماند؛ Geography فقط هویت پایدار و فهرست شهر واقعی همان استان را اضافه می‌کند.
  const [geoCountryId, setGeoCountryId] = useState<string | null>(null);
  const [geoAreas, setGeoAreas] = useState<StorefrontGeographyPlace[]>([]);
  const [geoCities, setGeoCities] = useState<StorefrontGeographyPlace[]>([]);
  const LEGACY_STOREFRONT_COUNTRY = "IR";

  /**
   * TB-230: نسل درخواست. پاسخ قدیمی/بی‌ترتیب هرگز جای پاسخ جاری را نمی‌گیرد و درخواستی که
   * هویت مقصدش تغییر کرده، وضعیت «در انتظار» را هم پاک نمی‌کند.
   */
  const projectionGeneration = useRef(createRequestGeneration());
  /**
   * TB-230-R1: هویت مقصدِ تأییدشده/درخواست‌شده/شکست‌خورده جدا نگه داشته می‌شود. «شروع درخواست» هرگز
   * به‌معنای موفقیت نیست، یک بولین بارگذاری تصمیم‌گیر نیست، و خطای کهنه وضعیت درخواست تازه را
   * دست نمی‌زند. `ref` برای تصمیم همگام (مثلاً جلوگیری از کلیک تکراری Retry) و `state` برای رندر.
   */
  const destinationRefreshRef = useRef<DestinationRefreshSnapshot>(createDestinationRefreshSnapshot());
  const [destinationRefresh, setDestinationRefresh] = useState<DestinationRefreshSnapshot>(
    destinationRefreshRef.current,
  );
  const commitDestinationRefresh = useCallback((next: DestinationRefreshSnapshot) => {
    if (next === destinationRefreshRef.current) return;
    destinationRefreshRef.current = next;
    setDestinationRefresh(next);
  }, []);

  const refreshProjection = useCallback(async (
    province?: string,
    method?: string | null,
    city?: string,
    destination?: GeographyDestinationIdentifiers | null,
    options?: { rehydrateDraft?: boolean; destinationKey?: string },
  ) => {
    const sequence = projectionGeneration.current.next();
    const rehydrateDraft = options?.rehydrateDraft !== false;
    // کلید مقصد فقط وقتی داده می‌شود که این فراخوانی «تازه‌سازی مقصد» باشد؛ مسیر legacy بدون کلید
    // رفتار قبلی خودش را دارد و هیچ قفلی نمی‌گیرد.
    const trackedKey = options?.destinationKey ?? null;
    if (trackedKey !== null) {
      commitDestinationRefresh(beginDestinationRefresh(destinationRefreshRef.current, trackedKey));
    }
    try {
      const cart = await loadStorefrontCart();
      if (!projectionGeneration.current.isCurrent(sequence)) return;
      if (!cart?.cartId) {
        setError("سبد خرید پیدا نشد.");
        setProjection(null);
        if (trackedKey !== null) {
          commitDestinationRefresh(failDestinationRefresh(destinationRefreshRef.current, trackedKey));
        }
        return;
      }
      const page = await loadShippingProjection({
        cartId: cart.cartId,
        provinceName: province || undefined,
        cityName: city || undefined,
        destination: destination ?? null,
        methodCode: method || undefined,
        // TB-237: همان قصد کوپنِ همین context در خواندن هم فرستاده می‌شود تا مبلغ کالا/گروه‌ها با
        // همان تخفیفی که بعداً ثبت می‌شود هم‌خوان باشد.
        couponCode: readStoredCouponCodeRef.current,
      });
      if (!projectionGeneration.current.isCurrent(sequence)) return;
      setCartLines(cart.lines);
      setProjection(page);
      // موفقیت همین درخواست، هویت تأییدشده را جلو می‌برد و قفل شکست همان کلید را پاک می‌کند.
      if (trackedKey !== null) {
        commitDestinationRefresh(completeDestinationRefresh(destinationRefreshRef.current, trackedKey));
      }
      // TB-245-R6: پیام بازاعتبارسنجی به error عملیاتی کپی نمی‌شود؛ advisory از projection جاری + choices مشتق می‌شود.

      const clampDate = (candidate: string | null | undefined) => {
        const min = page.minimumDeliveryDate;
        if (!min) return candidate ?? "";
        if (!candidate || candidate < min) return min;
        return candidate;
      };

      // مقصد‌محور: هیچ بازنویسی روی ورودی تایپ‌شدهٔ گیرنده/آدرس انجام نمی‌شود.
      if (!rehydrateDraft) {
        if (method) {
          setMethodCode(method);
          setDeliveryDate((prev) => clampDate(prev));
        }
        return;
      }

      if (page.draft) {
        setAddress({
          firstName: page.draft.firstName,
          lastName: page.draft.lastName,
          recipientName: page.draft.recipientName,
          contactMobile: page.draft.contactMobile,
          provinceName: page.draft.provinceName,
          cityName: page.draft.cityName,
          postalAddress: page.draft.postalAddress,
          postalCode: page.draft.postalCode,
        });
        setSavedAddressId(page.draft.savedAddressId);
        setUseSavedAddress(Boolean(page.draft.savedAddressId));
        setMethodCode(page.selectedMethodCode ?? page.draft.shippingMethodCode);
        setDeliveryDate(clampDate(page.draft.selectedDeliveryDate));
        setDeliveryTime(page.draft.selectedDeliveryTimeWindow ?? "");
        setNotes(page.draft.customerNote ?? "");
      } else if (method) {
        setMethodCode(method);
        setDeliveryDate((prev) => clampDate(prev));
      } else if (page.selectedMethodCode) {
        setMethodCode(page.selectedMethodCode);
        setDeliveryDate((prev) => clampDate(prev));
      }
    } catch (cause) {
      // فقط خطای همین درخواست جاری می‌تواند وضعیت را عوض کند؛ خطای کهنه هیچ‌چیز را دست نمی‌زند.
      if (!projectionGeneration.current.isCurrent(sequence)) return;
      if (trackedKey !== null) {
        // شکست تازه‌سازی مقصد: قیمت قبلی «جاری» نمی‌شود و قفل Retry صریح برای همان کلید می‌نشیند.
        commitDestinationRefresh(failDestinationRefresh(destinationRefreshRef.current, trackedKey));
      } else {
        setError(toCustomerShippingMessage(cause, locale));
      }
    }
  }, [commitDestinationRefresh, locale]);

  /* TB-230: بدنهٔ بالا تنها مسیر معتبر تازه‌سازی است. */

  useEffect(() => {
    // بارگذاری اولیه برای هویت «هیچ مقصد» است تا پیش‌نمایش اولیه هم به همین هویت بسته شود.
    void refreshProjection(undefined, undefined, undefined, null, {
      // TB-238: هویت پاسخ = مقصد + قصد کوپن؛ همان کلیدی که این خواندن واقعاً برایش انجام شده.
      destinationKey: shippingResponseIdentityKey(
        destinationIdentityKey(null),
        readStoredCouponCodeRef.current,
      ),
    }).catch((cause: unknown) =>
      setError(toCustomerShippingMessage(cause, locale)),
    );
    void listCheckoutSavedAddresses()
      .then((result) => setSavedAddresses(result.addresses))
      .catch(() => setSavedAddresses(null));
  }, [refreshProjection, locale]);

  // انتخاب «هر خط» ذخیره‌شده هنگام بازگشت/رفرش بازیابی می‌شود؛ روش نامعتبر بازیابی نمی‌شود و
  // هیچ تبدیل خودکار روش رخ نمی‌دهد (fail-closed).
  useEffect(() => {
    const draft = projection?.draft;
    if (!draft || cartLines.length <= 1) return;
    setLineMethodByLine((prev) => ({
      ...prev,
      ...restoreLineMethodSelections({
        lines: cartLines,
        persistedGroups: draft.shippingGroups.map((group) => ({
          sellerPartyId: group.sellerPartyId,
          methodCode: group.methodCode,
          cartLineIds: group.cartLineIds ?? [],
        })),
        methods: projection.methods,
      }),
    }));
  }, [projection, cartLines]);

  const provinces: StorefrontProvinceOption[] = projection?.provinces ?? [];
  const provinceOptions = provinces.map((p) => ({ value: p.label, label: p.label, cities: p.cities }));

  // --- Geography-backed destination identity (067) ----------------------------------------------
  // کشور پایهٔ فروشگاه (ایران) با تطبیق دقیق کد؛ سپس ناحیهٔ اداری منطبق با استان انتخاب‌شده، و در
  // نهایت شهرهای همان ناحیه. هر مرحله فقط با شناسهٔ پایدار کار می‌کند و هیچ‌جا حدس زده نمی‌شود.
  useEffect(() => {
    let active = true;
    void (async () => {
      const countries = await loadStorefrontGeographyCountries();
      if (!active) return;
      const country = countries.state === "ok"
        ? findCountryByCode(countries.data, LEGACY_STOREFRONT_COUNTRY)
        : null;
      if (!country) {
        // خواندن عمومی Geography در دسترس نیست: مسیر قدیمی دست‌نخورده ادامه می‌یابد.
        setGeoCountryId(null);
        setGeoAreas([]);
        return;
      }
      setGeoCountryId(country.id);
      const areas = await loadStorefrontGeographyAreas(country.id);
      if (!active) return;
      setGeoAreas(areas.state === "ok" ? areas.data : []);
    })();
    return () => { active = false; };
  }, []);

  const legacyProvinceForSelection = provinces.find(
    (p) => p.label === address.provinceName || p.code === address.provinceName,
  ) ?? null;

  const selectedArea = useMemo(
    () => (geoAreas.length > 0
      ? matchAreaForLegacyProvince(geoAreas, {
          code: legacyProvinceForSelection?.code ?? null,
          label: address.provinceName || null,
        })
      : null),
    [geoAreas, legacyProvinceForSelection, address.provinceName],
  );

  useEffect(() => {
    let active = true;
    if (!geoCountryId || !selectedArea) {
      setGeoCities([]);
      return () => { active = false; };
    }
    void (async () => {
      const cities = await loadStorefrontGeographyCities(geoCountryId, selectedArea.id);
      if (!active) return;
      setGeoCities(cities.state === "ok" ? cities.data : []);
    })();
    return () => { active = false; };
  }, [geoCountryId, selectedArea]);

  /** شهر انتخاب‌شده در فهرست Geography همان ناحیه؛ ابهام/عدم تطبیق ⇒ null (بدون حدس). */
  const selectedCity = useMemo(
    () => (geoCities.length > 0
      ? matchCityInArea(geoCities, { label: address.cityName || null })
      : null),
    [geoCities, address.cityName],
  );

  const destinationIdentifiers = useMemo(
    () => buildDestinationIdentifiers({
      countryId: geoCountryId,
      area: selectedArea,
      city: selectedCity,
    }),
    [geoCountryId, selectedArea, selectedCity],
  );

  /**
   * TB-230 — اتصال واقعی مقصد به پیش‌نمایش capture‌شده.
   *
   * فقط وقتی پیش‌نمایش روشن است اجرا می‌شود (حالت خاموش/قدیمی دست‌نخورده می‌ماند). ملاک، کلید پایدار
   * مقصد تأییدشده است؛ رندر نامرتبط درخواست نمی‌سازد، پاسخ قدیمی دور ریخته می‌شود و تا رسیدن پاسخ تازه
   * هیچ قیمت قبلی «جاری» نمایش داده نمی‌شود. ورودی تایپ‌شدهٔ گیرنده/آدرس بازنویسی نمی‌شود.
   */
  const destinationKey = destinationIdentityKey(destinationIdentifiers);
  /**
   * TB-238: هویت **پاسخ** فقط مقصد نیست؛ همان خواندن با قصد کوپن انجام می‌شود، پس تغییر/پاک‌کردن کوپن
   * هم پاسخ قبلی را «کهنه» می‌کند. کلید نهایی همان کلید هماهنگ‌کننده است تا پول/تاریخ/تأیید انتخاب
   * تنها برای همین ترکیب «جاری» باشد.
   */
  const responseIdentity = shippingResponseIdentityKey(destinationKey, couponIntent);
  const capturedPreviewActive = projection?.capturedPreview != null;

  /**
   * وضعیت صریح مقصد نسبت به هویت فعلی. `current` تنها حالتی است که پول/تاریخ موجود «جاری» است؛
   * در `pending` و `failed` قیمت قبلی پنهان می‌شود و در `failed` فقط Retry صریح همان کلید هست.
   */
  const destinationPreviewMode = useMemo(
    () => resolveDestinationPreviewMode(destinationRefresh, responseIdentity),
    [destinationRefresh, responseIdentity],
  );

  /**
   * TB-230-R1 / TB-245-R3: در انتظار/شکست/مقصد ناقص، آخرین کارت‌های غیرخالی + انتخاب موقت می‌مانند
   * (بدون پرش خالی‌شدن) ولی پول تأییدشده نیست و Continue از مسیر confirmed بسته می‌ماند.
   */
  const lastNonEmptyCapturedPreviewRef = useRef<StorefrontShippingProjection["capturedPreview"]>(null);
  const capturedPreviewForCards = useMemo(() => {
    const preview = projection?.capturedPreview ?? null;
    if (preview?.state === "ok" && preview.enabled && preview.groups.length > 0) {
      lastNonEmptyCapturedPreviewRef.current = preview;
      if (destinationPreviewMode === "current") return preview;
    }
    const pendingOrFailed = destinationPreviewMode === "pending" || destinationPreviewMode === "failed";
    const incompleteCurrent =
      destinationPreviewMode === "current"
      && preview?.state === "ok"
      && (preview.groups.length === 0 || !preview.enabled);
    if (!pendingOrFailed && !incompleteCurrent) return preview;
    const base = lastNonEmptyCapturedPreviewRef.current;
    if (!base || base.state !== "ok" || base.groups.length === 0) {
      if (!preview || preview.state !== "ok") return preview;
      return {
        ...preview,
        groups: [],
        selectionEnabled: false,
        unavailableReason: destinationPreviewMode === "failed"
          ? "storefront.captured_preview.destination_failed"
          : "storefront.captured_preview.destination_pending",
      };
    }
    return {
      ...base,
      selectionEnabled: false,
      unavailableReason: destinationPreviewMode === "failed"
        ? "storefront.captured_preview.destination_failed"
        : (preview?.unavailableReason ?? "storefront.captured_preview.destination_pending"),
    };
  }, [projection, destinationPreviewMode]);

  /**
   * TB-238 — قصد ثبت/ارسال فقط از پاسخِ **تأییدشدهٔ همین هویت** (مقصد + کوپن + نسخهٔ سبد) ساخته می‌شود.
   * تا پیش از این، `isValid`/سازندهٔ قصد از نمای خام استفاده می‌کردند: هنگام pending/failed کارت‌ها
   * پنهان بودند ولی context کهنه هنوز قابل انتخاب/ارسال بود. اکنون نبودِ تأیید صریح = قصد `null`.
   */
  const capturedPreviewConfirmed = capturedPreviewActive && destinationPreviewMode === "current";
  const capturedPreviewForIntent = capturedPreviewConfirmed ? projection?.capturedPreview ?? null : null;

  /**
   * TB-237 / TB-244-R3 / TB-245-R1 / TB-245-R3: هویت مسیریابی+تقویم/نقل‌قول، نه کامل‌بودن فرم گیرنده.
   * تغییر نام/موبایل/کدپستی/نشانی/یادداشت این کلید را عوض نمی‌کند.
   * کوپن/نسخهٔ سبد همه را پاک می‌کند؛ مقصد انتخاب را موقت نگه می‌دارد تا اثرانگشت پاسخ تازه؛
   * تغییر اثرانگشت گروه فقط همان گروه را.
   */
  const capturedContextKey = capturedSelectionContextKey({
    destinationKey: responseIdentity,
    couponCode: couponIntent,
    cartVersion: projection?.cartVersion ?? 0,
    // TB-237-R1: هویت کامل پاسخ تأییدشده (هر گروه: بازتاب‌ها + مبلغ کالا + تقویم) بخشی از context است.
    preview: projection?.capturedPreview ?? null,
  });
  const nextRoutingIdentity = useMemo<CapturedSelectionRoutingIdentity>(
    () => ({
      destinationKey: responseIdentity,
      couponCode: couponIntent,
      cartVersion: projection?.cartVersion ?? 0,
    }),
    [responseIdentity, couponIntent, projection?.cartVersion],
  );
  const capturedContextKeyRef = useRef<string | null>(null);
  useEffect(() => {
    if (capturedContextKeyRef.current === capturedContextKey) return;
    capturedContextKeyRef.current = capturedContextKey;
    const preview = projection?.capturedPreview ?? null;
    setCapturedChoices((prev) => {
      const reconciled = reconcileCapturedChoicesAgainstPreview(prev, preview, {
        previousRouting: capturedRoutingRef.current,
        nextRouting: nextRoutingIdentity,
        previousFingerprints: capturedFingerprintsRef.current,
      });
      capturedFingerprintsRef.current = reconciled.fingerprints;
      setCapturedFingerprints(reconciled.fingerprints);
      capturedRoutingRef.current = nextRoutingIdentity;
      return reconciled.choices;
    });
  }, [capturedContextKey, projection?.capturedPreview, nextRoutingIdentity]);

  const destinationContext = useRef({ province: "", city: "", method: "" });  destinationContext.current = {
    province: address.provinceName,
    city: address.cityName,
    method: methodCode ?? "",
  };

  useEffect(() => {
    const plan = planDestinationRefresh({
      capturedActive: capturedPreviewActive,
      snapshot: destinationRefresh,
      destinationKey,
      identityKey: responseIdentity,
      destination: destinationIdentifiers,
    });
    if (plan.action === "skip") return;
    const context = destinationContext.current;
    void refreshProjection(
      context.province,
      context.method || null,
      context.city,
      plan.destination,
      // ورودی تایپ‌شده بازنویسی نمی‌شود؛ کلید پایدار این درخواست ثبت می‌شود.
      { rehydrateDraft: !plan.preserveTypedAddress, destinationKey: plan.key },
    );
  }, [capturedPreviewActive, destinationRefresh, destinationKey, responseIdentity, destinationIdentifiers, refreshProjection]);

  /**
   * تنها راه تکرار یک تازه‌سازی شکست‌خورده: یک Retry صریح برای همان کلید.
   * کلیک تکراری/رندر مجدد هیچ درخواست دومی نمی‌سازد (قفل همگام در همان لحظه بسته می‌شود).
   */
  const retryDestinationRefresh = useCallback(() => {
    if (!canRetryDestinationRefresh(destinationRefreshRef.current, responseIdentity)) return;
    const context = destinationContext.current;
    void refreshProjection(
      context.province,
      context.method || null,
      context.city,
      destinationIdentifiers,
      { rehydrateDraft: false, destinationKey: responseIdentity },
    );
  }, [responseIdentity, destinationIdentifiers, refreshProjection]);

  /** فهرست شهر: اگر Geography برای این استان شهر واقعی داد از آن، وگرنه همان کاتالوگ قدیمی. */
  const cityOptions = useMemo(() => {
    if (selectedArea && geoCities.length > 0) {
      return geoCities.map((c) => c.label);
    }
    const match = provinces.find((p) => p.label === address.provinceName || p.code === address.provinceName);
    return match?.cities ?? [];
  }, [selectedArea, geoCities, provinces, address.provinceName]);

  const selectedMethod = projection?.methods.find((m) => m.methodCode === methodCode) ?? null;

  // --- نمایش گروهی اقلام (فروشندهٔ authoritative + روش هر خط) ---------------------------------
  // خطوط سبد و فروشندهٔ هر خط از projection واقعی سبد می‌آید؛ هیچ فروشنده/انبار جعلی ساخته نمی‌شود.
  const sellerGroups = useMemo(() => {
    const bySeller = new Map<string, { sellerPartyId: string; sellerDisplayName: string; lines: StorefrontCartLine[] }>();
    for (const line of cartLines) {
      const existing = bySeller.get(line.sellerPartyId);
      if (existing) existing.lines.push(line);
      else {
        bySeller.set(line.sellerPartyId, {
          sellerPartyId: line.sellerPartyId,
          sellerDisplayName: line.sellerDisplayName,
          lines: [line],
        });
      }
    }
    return [...bySeller.values()];
  }, [cartLines]);

  /**
   * (135) حالت «انتخاب هر خط» وقتی سبد بیش از یک خط قابل‌ارسال دارد فعال می‌شود — چه چند فروشنده،
   * چه یک فروشنده با چند خط. سبد تک‌خطی همان مسیر و همان کارت قدیمی را دست‌نخورده نگه می‌دارد.
   */
  const isGroupedCart = cartLines.length > 1;

  const methodByCode = useMemo(() => {
    const map = new Map<string, StorefrontShippingMethod>();
    for (const method of projection?.methods ?? []) map.set(method.methodCode, method);
    return map;
  }, [projection]);

  /**
   * TB-165: توضیح سطح-روش برای روش‌های بدون نرخ معتبر. تنها از پاسخ سرور؛ گیت خاموش/پاسخ قدیمی
   * (`unavailableMethods === null`) ⇒ فهرست خالی و رفتار دقیقاً قبلی.
   */
  const unavailableNotices = useMemo(
    () =>
      resolveShippingUnavailableNotices({
        unavailableMethods: projection?.unavailableMethods ?? null,
        methods: projection?.methods ?? [],
      }),
    [projection],
  );

  // گروه‌ها فقط با (فروشندهٔ واقعی خط، کد روش authoritative) ساخته می‌شوند؛ هر خط دقیقاً یک گروه.
  const itemGrouping = useMemo(
    () =>
      buildShippingItemGroups({
        lines: cartLines,
        methodCodeByLine: lineMethodByLine,
        methods: projection?.methods ?? [],
      }),
    [cartLines, lineMethodByLine, projection],
  );

  const groupSelectionsByMethod = itemGrouping.groups;

  const groupedShippingAmount = groupSelectionsByMethod.reduce((sum, group) => sum + group.method.priceAmount, 0);
  const allGroupsHaveMethod = isItemGroupingComplete(itemGrouping, cartLines);

  /** (150) افق مستقل هر گروه از ردیف authoritative سرور؛ بدون تاریخ/تلاقی در کلاینت. */
  const groupSchedules = useMemo(
    () => resolveGroupSchedules({ isGroupedCart, projection, groups: groupSelectionsByMethod }),
    [isGroupedCart, projection, groupSelectionsByMethod],
  );

  /**
   * (150) کارت‌ها به‌تفکیک **گروه ارسال واقعی** (فروشندهٔ سبد × روش canonical): دو فروشنده با روش
   * یکسان دو کارت مستقل می‌گیرند و یک فروشنده با دو روش هم دو کارت. خطوط بدون روش در بلوک انتخاب
   * روش همان فروشنده می‌مانند. شناسهٔ نمایشی از شناسهٔ پایدار سرور می‌آید (اگر ذخیره شده باشد).
   */
  const groupCards = useMemo<ShippingGroupCard[]>(
    () =>
      groupSelectionsByMethod.map((group) => ({
        key: group.key,
        identity: groupSchedules[group.key]?.shippingGroupId ?? group.key,
        sellerPartyId: group.sellerPartyId,
        sellerDisplayName: group.sellerDisplayName,
        methodCode: group.methodCode,
        methodLabel: group.method.label,
        amount: group.method.priceAmount,
        lines: group.lines,
      })),
    [groupSelectionsByMethod, groupSchedules],
  );

  const unassignedSellerBlocks = useMemo<UnassignedSellerBlock[]>(
    () =>
      sellerGroups
        .map((seller) => ({
          sellerPartyId: seller.sellerPartyId,
          sellerDisplayName: seller.sellerDisplayName,
          lines: seller.lines.filter((line) => !(lineMethodByLine[line.lineId] ?? "")),
        }))
        .filter((seller) => seller.lines.length > 0),
    [sellerGroups, lineMethodByLine],
  );

  // انتخاب هر گروه از سرور بازیابی/پاک‌سازی می‌شود؛ تغییر یک گروه بقیه را دست نمی‌زند.
  useEffect(() => {
    if (!isGroupedCart) return;
    setGroupSelections((prev) => mergeGroupSelections({ previous: prev, schedules: groupSchedules }));
  }, [isGroupedCart, groupSchedules]);

  // افق مسیر تک‌گروهی (بدون تغییر رفتار قبلی): دقیقاً فیلدهای همان projection.
  const singleGroupHorizon = useMemo(() => resolveSingleGroupHorizon(projection), [projection]);

  const shippingAmount = isGroupedCart
    ? groupedShippingAmount
    : selectedMethod?.priceAmount ?? projection?.selectedShippingAmount ?? 0;
  const payable = (projection?.subtotalExclusiveOfTax ?? 0) + shippingAmount;

  // TB-229-R1: پیش‌نمایش روشن یعنی مسیر قدیمی هیچ هزینه/تاریخی را «محاسبه‌شده» نمایش نمی‌دهد.
  // TB-230: همین پرچم (بالاتر، همراه هماهنگ‌کنندهٔ مقصد) یک‌بار تعریف شده است.

  /**
   * TB-245-R5 — خلاصهٔ مبلغ capture‌شده فقط وقتی هویت مقصد جاری است؛ در pending/failed مخفی.
   * Continue همچنان فقط از resolveShippingContinueState روشن می‌شود.
   */
  const capturedSummary = useMemo(
    () =>
      projectCapturedShippingSummary({
        preview: projection?.capturedPreview ?? null,
        choices: capturedChoices,
        confirmed: capturedPreviewConfirmed,
      }),
    [projection?.capturedPreview, capturedChoices, capturedPreviewConfirmed],
  );

  /** برچسب فروشنده از خطوط سبد با هویت sellerPartyId؛ نه تطبیق برچسب. */
  const sellerLabelByPartyId = useMemo(() => {
    const map: Record<string, string> = {};
    for (const line of cartLines) {
      if (!line.sellerPartyId || map[line.sellerPartyId]) continue;
      const label = (line.sellerDisplayName ?? "").trim();
      if (label) map[line.sellerPartyId] = label;
    }
    return map;
  }, [cartLines]);

  /**
   * TB-245-R6 — advisory بازاعتبارسنجی فقط وقتی هنوز انتخاب capture‌شده ناقص است.
   * با کامل‌شدن method/date/slot همه گروه‌ها خاموش می‌شود؛ error شبکه/ذخیره دست نمی‌خورد.
   */
  const capturedRevalidationAdvisory = useMemo(
    () =>
      resolveCapturedRevalidationAdvisory({
        confirmed: capturedPreviewConfirmed,
        preview: projection?.capturedPreview ?? null,
        choices: capturedChoices,
        projectionMessage: projection?.revalidationMessage ?? null,
        sellerLabelByPartyId,
        locale,
      }),
    [
      capturedPreviewConfirmed,
      projection?.capturedPreview,
      projection?.revalidationMessage,
      capturedChoices,
      sellerLabelByPartyId,
      locale,
    ],
  );

  /**
   * TB-240-R7 — یک مرجع واحد برای روشن‌بودن «ادامه به پرداخت» + دلیل کوتاه مالک آن.
   *
   * پیش از این فقط `isValid` وجود داشت و دکمهٔ غیرفعال هیچ توضیحی نداشت؛ کاربر فقط یک دکمهٔ خاکستری
   * می‌دید. اکنون همان تصمیم قبلی (بدون هیچ شل‌شدنی) به یک دلیل کاربری ترجمه می‌شود.
   */
  const legacyMethodReady = isGroupedCart ? allGroupsHaveMethod : Boolean(methodCode);
  const legacyScheduleReady = isGroupedCart
    ? allGroupSchedulesComplete({ schedules: groupSchedules, selections: groupSelections })
    : Boolean(deliveryDate) && Boolean(deliveryTime)
      && isShippingDateHorizonComplete(singleGroupHorizon, deliveryDate, deliveryTime);
  const continueState = resolveShippingContinueState({
    address: {
      recipient:
        Boolean(address.firstName.trim() && address.lastName.trim())
        || Boolean(savedAddressId && address.recipientName.trim()),
      contactMobile: Boolean(address.contactMobile.trim()),
      province: Boolean(address.provinceName.trim()),
      city: Boolean(address.cityName.trim()),
      postalAddress: Boolean(address.postalAddress.trim()),
      postalCode: Boolean(address.postalCode.trim()),
    },
    captured: {
      active: capturedPreviewActive,
      confirmed: capturedPreviewConfirmed,
      preview: capturedPreviewForIntent,
      choices: capturedChoices,
    },
    legacy: {
      available: (projection?.methods.length ?? 0) > 0,
      methodReady: legacyMethodReady,
      scheduleReady: legacyScheduleReady,
    },
  });
  const isValid = continueState.ready;
  const continueBlockerGroupKey = continueState.blocker?.groupKey ?? null;
  const continueBlockerGroupLabel = (() => {
    if (!continueBlockerGroupKey) return null;
    const group = capturedPreviewForIntent?.groups.find((entry) => entry.groupKey === continueBlockerGroupKey);
    if (!group) return null;
    return cartLines.find((line) => line.sellerPartyId === group.sellerPartyId)?.sellerDisplayName ?? null;
  })();
  const continueBlockerText = describeShippingContinueBlocker(continueState.blocker, {
    locale,
    groupLabel: continueBlockerGroupLabel,
  });

  function selectSaved(row: CustomerAddress) {
    const mapped = shippingFromCustomerAddress(row);
    setAddress({
      firstName: mapped.firstName,
      lastName: mapped.lastName,
      recipientName: mapped.recipientName,
      contactMobile: mapped.contactMobile,
      provinceName: mapped.provinceName,
      cityName: mapped.cityName,
      postalAddress: mapped.postalAddress,
      postalCode: mapped.postalCode,
    });
    setSavedAddressId(row.addressId);
    setUseSavedAddress(true);
    setShowSaved(false);
    // TB-245-R3: در مسیر capture، هماهنگ‌کنندهٔ مقصد تنها مالک تازه‌سازی است (بدون درخواست موازی).
    if (projection?.capturedPreview == null) {
      void refreshProjection(mapped.provinceName, methodCode, mapped.cityName).catch((cause: unknown) =>
        setError(toCustomerShippingMessage(cause, locale)),
      );
    }
  }

  async function onSelectMethod(code: string) {
    setMethodCode(code);
    setError(null);
    try {
      await refreshProjection(address.provinceName, code, address.cityName, destinationIdentifiers);
    } catch (cause) {
      setError(toCustomerShippingMessage(cause, locale));
    }
  }

  /**
   * TB-237: انتخاب یک روش capture‌شده. تاریخ پیش‌فرض همان روش (زودترین مجاز) فقط وقتی انتخاب می‌شود
   * که قبلاً تاریخی برای همین روش نبود؛ تغییر روش تاریخِ روش قبلی را حمل نمی‌کند.
   */
  const selectCapturedMethod = useCallback((groupKey: string, methodKey: string, date: string | null) => {
    setCapturedChoices((prev) => {
      const current = prev[groupKey];
      const sameMethod = current?.methodKey === methodKey;
      const separator = methodKey.indexOf("\u001f");
      const serviceCode = separator >= 0 ? methodKey.slice(0, separator) : methodKey;
      const optionCode = separator >= 0 ? methodKey.slice(separator + 1) : "";
      const keepSlot = (date ?? (sameMethod ? current?.date ?? null : null)) === current?.date;
      const next = {
        ...prev,
        [groupKey]: {
          methodKey,
          serviceCode,
          optionCode: optionCode.length > 0 ? optionCode : null,
          date: date ?? (sameMethod ? current?.date ?? null : null),
          // TB-241: تغییر تاریخ/روش انتخاب نوبت قبلی را نگه نمی‌دارد؛ نوبت دوباره انتخاب می‌شود.
          slotStartTicks: date !== null && keepSlot ? current?.slotStartTicks ?? null : null,
          slotEndTicks: date !== null && keepSlot ? current?.slotEndTicks ?? null : null,
        },
      };
      const fingerprints = fingerprintsForCapturedChoices(projection?.capturedPreview ?? null, next);
      capturedFingerprintsRef.current = fingerprints;
      setCapturedFingerprints(fingerprints);
      if (!capturedRoutingRef.current) {
        capturedRoutingRef.current = nextRoutingIdentity;
      }
      return next;
    });
  }, [projection?.capturedPreview, nextRoutingIdentity]);

  /**
   * TB-241: انتخاب صریح نوبت. فقط همین وظیفه را دارد: همان گروه/روش/تاریخ با تیک‌های دقیقی که
   * سرور در پاسخ داده بود. هیچ ساعت/پنجره‌ای اینجا ساخته نمی‌شود.
   */
  const selectCapturedSlot = useCallback(
    (groupKey: string, methodKey: string, date: string, startTicks: number, endTicks: number) => {
      setCapturedChoices((prev) => {
        const separator = methodKey.indexOf("\u001f");
        const serviceCode = separator >= 0 ? methodKey.slice(0, separator) : methodKey;
        const optionCode = separator >= 0 ? methodKey.slice(separator + 1) : "";
        const next = {
          ...prev,
          [groupKey]: {
            methodKey,
            serviceCode,
            optionCode: optionCode.length > 0 ? optionCode : null,
            date,
            slotStartTicks: startTicks,
            slotEndTicks: endTicks,
          },
        };
        const fingerprints = fingerprintsForCapturedChoices(projection?.capturedPreview ?? null, next);
        capturedFingerprintsRef.current = fingerprints;
        setCapturedFingerprints(fingerprints);
        if (!capturedRoutingRef.current) {
          capturedRoutingRef.current = nextRoutingIdentity;
        }
        return next;
      });
    },
    [projection?.capturedPreview, nextRoutingIdentity],
  );

  async function persistAndContinue() {
    if (!projection || !isValid) return;
    const requestedGroups: StorefrontShippingGroupSelectionInput[] = isGroupedCart
      ? groupSelectionsByMethod.map((group) => ({
          shippingMethodCode: group.methodCode,
          // شناسه‌های واقعی خطوط سبد — هیچ خطی حدس زده یا دوباره اختصاص داده نمی‌شود.
          cartLineIds: group.lines.map((line) => line.lineId),
          serviceCode: group.method.serviceCode ?? null,
          optionCode: null,
          // (150) زمان‌بندی **همین گروه**؛ نه یک تاریخ سراسری برای همهٔ گروه‌ها.
          selectedDeliveryDate: groupSelections[group.key]?.deliveryDate ?? "",
          selectedDeliveryTimeWindow: groupSelections[group.key]?.deliveryTime ?? "",
        }))
      : [];
    const primaryMethodCode = isGroupedCart ? requestedGroups[0]?.shippingMethodCode ?? "" : methodCode ?? "";
    /** (150) تنها گروهِ سبد: همان shorthand قدیمی تک‌گروهی معتبر است (سرور فقط >۱ گروه را چندگروهی می‌داند). */
    const onlyGroupSelection = groupSelectionsByMethod.length === 1
      ? groupSelections[groupSelectionsByMethod[0].key]
      : undefined;
    /**
     * TB-237: قصد capture‌شده فقط از همان پاسخ موفق ساخته می‌شود: بازتاب دقیق snapshot/مبدأ/نسخه/ناحیه/
     * ردیف + مبلغ کالای همان گروه + تاریخ مجاز همان روش. هیچ روش/تاریخ/مبلغی حدس زده نمی‌شود و هیچ
     * shorthand قدیمی مخلوط نمی‌شود. نبود هر بازتاب یعنی قصد ناقص ⇒ ارسال نمی‌شود.
     */
    const capturedGroups = capturedPreviewActive
      ? buildCapturedSelectionIntent(capturedPreviewForIntent, capturedChoices)
      : null;
    if (capturedPreviewActive && !capturedPreviewConfirmed) {
      setError(locale === "fa"
        ? "پاسخ تازهٔ ارسال برای این مقصد/کوپن هنوز تأیید نشده است؛ تا رسیدن پاسخ معتبر صبر کنید و دوباره تلاش کنید."
        : "The shipping response for this destination/coupon is not confirmed yet; wait for the current answer and try again.");
      return;
    }
    if (capturedPreviewActive && capturedGroups === null) {
      setError(locale === "fa"
        ? "برای هر گروه یک روش و تاریخ معتبر انتخاب کنید و دوباره تلاش کنید."
        : "Choose a valid method and date for every group, then try again.");
      return;
    }
    /**
     * TB-237-R1: نسخهٔ ریشهٔ CAS فقط از سرور می‌آید.
     *
     * - پیش‌نویس ذخیره‌شده با نسخهٔ معتبر ⇒ همان `draft.selectionRevision` دقیق.
     * - نمای قدیمی `draft` غایب ولی ریشهٔ capture‌شده موجود ⇒ `capturedPreview.selectionRevision`
     *   (ساختهٔ سرور از همان ریشهٔ ذخیره‌شده؛ «0» تنها یعنی ریشه اثباتاً غایب). این حالت هنگام
     *   ورود دوباره به صفحه رخ می‌دهد؛ فرستادن «0» آنجا `storefront.captured_selection.stale` واقعی
     *   می‌سازد و ذخیرهٔ درست را بی‌دلیل رد می‌کند.
     * - هیچ نسخهٔ قابل‌استنادی نرسیده ⇒ محلی رد می‌شود؛ هیچ نسخه‌ای حدس زده نمی‌شود.
     */
    let expectedSelectionRevision: string | null = null;
    if (capturedPreviewActive) {
      expectedSelectionRevision = resolveCapturedSelectionRevision({
        draftRevision: projection.draft?.selectionRevision ?? null,
        previewRevision: projection.capturedPreview?.selectionRevision ?? null,
      });
      if (expectedSelectionRevision === null) {
        setError(locale === "fa"
          ? "نسخهٔ ثبت‌شدهٔ ارسال از سرور دریافت نشد؛ صفحه را تازه کنید و دوباره تلاش کنید."
          : "The stored shipping revision could not be confirmed; refresh and try again.");
        return;
      }
    }
    const effectiveMethodCode = capturedPreviewActive
      ? (capturedGroups?.[0]?.serviceCode ?? "")
      : primaryMethodCode;
    if (!capturedPreviewActive && !effectiveMethodCode) return;
    /**
     * TB-237-R1: نگهبان همگام پیش از نخستین `await` — `busy` (state ری‌اکت) کلیک دوم در همان tick را
     * نمی‌بندد؛ این ref بلافاصله بسته می‌شود و در `finally` آزاد می‌شود. هیچ تلاش خودکار بعدی نیست.
     */
    if (saveInFlightRef.current) return;
    saveInFlightRef.current = true;
    setBusy(true);
    setError(null);
    setLimitCode(null);
    try {
      const savedDraft = await saveShippingSelection(projection.cartId, projection.cartVersion, {
        firstName: address.firstName,
        lastName: address.lastName,
        recipientName: composeRecipient(address),
        contactMobile: address.contactMobile,
        provinceName: address.provinceName,
        cityName: address.cityName,
        postalAddress: address.postalAddress,
        postalCode: address.postalCode,
        savedAddressId,
        // TB-237-R1: در مسیر capture‌شده، shorthand قدیمی (روش/تاریخ/بازه) **خالی** می‌ماند؛
        // نویسندهٔ سرور هر shorthand غیرخالی را `intent_invalid` می‌داند و مسیر قدیمی دست‌نخورده است.
        shippingMethodCode: capturedPreviewActive ? "" : effectiveMethodCode,
        // (150) مقدار اسکالری فقط برای سازگاری مسیر تک‌گروهی ارسال می‌شود؛ در سبد چندگروهی هیچ
        // تاریخ سراسری معتبر نیست و هر گروه زمان‌بندی خودش را جدا می‌فرستد.
        selectedDeliveryDate: capturedPreviewActive
          ? ""
          : (isGroupedCart ? onlyGroupSelection?.deliveryDate ?? "" : deliveryDate),
        selectedDeliveryTimeWindow: capturedPreviewActive
          ? ""
          : (isGroupedCart ? onlyGroupSelection?.deliveryTime ?? "" : deliveryTime),
        customerNote: notes,
        shippingGroups: capturedPreviewActive ? null : (isGroupedCart ? requestedGroups : null),
        capturedGroups,
        expectedSelectionRevision,
        // همان قصد کوپنِ همین context؛ پاک‌کردن صریح یعنی «بدون کوپن»، نه fallback به مقدار ذخیره‌شده.
        couponCode: couponIntent,
      });
      // TB-237-R1: نسخهٔ واقعیِ برگشتی از همان ذخیره، مقصد بعدیِ کلیک نهایی پرداخت است (متن دقیق).
      setSavedSelectionRevision(capturedPreviewActive ? savedDraft.selectionRevision ?? null : null);
      // ارسال فقط «پیش‌نویس» می‌شود و سبد Active می‌ماند. commit/رزرو/ساخت سفارش فقط با کلیک نهایی
      // پرداخت در صفحهٔ پرداخت رخ می‌دهد؛ اینجا هیچ درخواست commit ارسال نمی‌شود.
      router.push(localizePath(`/payment?cartId=${encodeURIComponent(projection.cartId)}`));
    } catch (cause) {
      setError(toCustomerShippingMessage(cause, locale));
      setLimitCode(cause instanceof StorefrontCartApiError ? cause.errorCode : null);
    } finally {
      saveInFlightRef.current = false;
      setBusy(false);
    }
  }

  async function submitNewAddress() {
    setBusy(true);
    setError(null);
    try {
      if (savedAddresses) {
        if (!newAddress.firstName.trim() || !newAddress.lastName.trim()) {
          throw new Error("نام و نام‌خانوادگی هر دو الزامی است.");
        }
        const created = await createCustomerAddress({
          firstName: newAddress.firstName,
          lastName: newAddress.lastName,
          recipientName: composeRecipient(newAddress),
          contactMobile: newAddress.contactMobile,
          country: "IR",
          provinceName: newAddress.provinceName,
          cityName: newAddress.cityName,
          postalCode: newAddress.postalCode,
          postalAddress: newAddress.postalAddress,
        });
        const list = await listCheckoutSavedAddresses();
        setSavedAddresses(list.addresses);
        selectSaved(created);
      } else {
        setAddress(newAddress);
        setSavedAddressId(null);
        setUseSavedAddress(false);
        if (projection?.capturedPreview == null) {
          await refreshProjection(newAddress.provinceName, methodCode, newAddress.cityName);
        }
      }
      setShowNewDialog(false);
      setNewAddress(emptyAddress);
    } catch (cause) {
      setError(toCustomerShippingMessage(cause, locale));
    } finally {
      setBusy(false);
    }
  }

  if (!projection) {
    return (
      <div className="min-h-screen bg-page" data-testid="shipping-page" data-storefront-surface-role="page">
        <ShippingHero itemCount={0} subtotalLabel="—" shippingDaysLabel="—" />
        <div className="py-16 text-center">
          {error ? <p className="text-sm text-red-600">{error}</p> : <p className="text-sm text-gray-500">در حال آماده‌سازی ارسال…</p>}
          <Link href="/cart" className="inline-flex mt-6 px-5 py-2.5 rounded-xl bg-primary text-white text-sm font-bold">
            بازگشت به سبد
          </Link>
        </div>
      </div>
    );
  }

  return (
    <div className="min-h-screen bg-page pb-10" data-testid="shipping-page" data-storefront-surface-role="page">
      <nav className="max-w-[1800px] mx-auto px-4 sm:px-6 pt-4 text-xs text-gray-500 mb-2 flex flex-wrap gap-2" aria-label="مسیر صفحه">
        <Link href="/cart" className="hover:text-primary">سبد خرید</Link>
        <span>/</span>
        <span className="text-gray-800">اطلاعات ارسال</span>
      </nav>
      <ShippingHero
        itemCount={projection.itemCount}
        subtotalLabel={formatOfferAmount(projection.subtotalExclusiveOfTax, projection.currency)}
        shippingDaysLabel={projection.capturedPreview !== null
          ? "—"
          : toPersianDigits(projection.maxSellerPreparationDays + (selectedMethod?.leadDays ?? 0))}
      />

      <section className="w-full bg-section-surface" data-storefront-surface-role="section">
        <div className="max-w-[1800px] mx-auto px-4 sm:px-6 py-8 md:py-10">
          {error ? (
            <div className="mb-4 bg-red-50 border border-red-100 rounded-xl px-4 py-3" data-testid="shipping-error">
              <StorefrontCheckoutLimitNotice errorCode={limitCode} message={error} />
            </div>
          ) : null}
          {capturedRevalidationAdvisory ? (
            <div
              className="mb-4 bg-red-50 border border-red-100 rounded-xl px-4 py-3 text-sm text-red-700"
              data-testid="shipping-revalidation-advisory"
              role="status"
            >
              {capturedRevalidationAdvisory.text}
            </div>
          ) : null}
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-4 md:gap-6">
            <div className="lg:col-span-2 space-y-4">
              {/* (150) آدرس و تحویل گیرنده: استخراج‌شده بدون هیچ تغییر رفتاری/بصری */}
              <StorefrontShippingAddressCards
                address={address}
                onAddressChange={setAddress}
                savedAddresses={savedAddresses}
                useSavedAddress={useSavedAddress}
                savedAddressId={savedAddressId}
                showSaved={showSaved}
                onToggleSaved={() => setShowSaved((v) => !v)}
                onSelectSaved={selectSaved}
                onOpenNewAddress={() => {
                  setShowNewDialog(true);
                  setUseSavedAddress(false);
                }}
                provinceOptions={provinceOptions}
                cityOptions={cityOptions}
                onProvinceChange={(provinceName) => {
                  // TB-245-R3: فقط state؛ مالک تازه‌سازی مقصد هماهنگ‌کنندهٔ destination-refresh است.
                  setAddress((a) => ({ ...a, provinceName, cityName: "" }));
                }}
              />

              {/* (150) یک کارت مستقل برای هر گروه ارسال واقعی؛ تاریخ/بازه داخل همان کارت.
                  TB-229-R1: وقتی پیش‌نمایش capture‌شده روشن است، همین کارت‌ها تنها نمایش ارسال‌اند
                  (سبد تک‌خطی هم از همین مسیر می‌آید) و هیچ کارت/روش/تاریخ قدیمی در کنارش رندر نمی‌شود. */}
              {isGroupedCart || projection.capturedPreview !== null ? (
                <StorefrontShippingGroupCards
                  groups={groupCards}
                  unassigned={unassignedSellerBlocks}
                  methodByLine={lineMethodByLine}
                  methods={projection.methods}
                  sellerMethodCodes={Object.fromEntries(sellerGroups.map(seller => [
                    seller.sellerPartyId, projection.shippingGroupHorizons
                      .filter(horizon => horizon.sellerPartyId === seller.sellerPartyId)
                      .map(horizon => horizon.methodCode),
                  ]))}
                  unavailableNotices={unavailableNotices}
                  currency={projection.currency}
   schedules={groupSchedules}
   selections={groupSelections}
                  capturedPreview={capturedPreviewForCards}
                  capturedChoices={capturedChoices}
                  onSelectCapturedMethod={selectCapturedMethod}
                  onSelectCapturedSlot={selectCapturedSlot}
                  destinationRefreshState={
                    capturedPreviewActive
                      ? (capturedPreviewConfirmed ? "current" : (destinationPreviewMode === "failed" ? "failed" : "pending"))
                      : null
                  }
                  onRetryDestination={retryDestinationRefresh}
                  onSelectMethod={(lineId, code) => setLineMethodByLine((prev) => ({ ...prev, [lineId]: code }))}
                  onSelectDate={(groupKey, value) =>
                    setGroupSelections((prev) => setGroupSelection(prev, groupKey, { deliveryDate: value }))
                  }
                  onSelectWindow={(groupKey, value) =>
                    setGroupSelections((prev) => setGroupSelection(prev, groupKey, { deliveryTime: value }))
                  }
                />
              ) : null}

              {/* (150) مسیر تک‌گروهی: روش + زمان تحویل؛ در سبد چندگروهی هر گروه کارت مستقل دارد. */}
              {isGroupedCart || projection.capturedPreview !== null ? null : (
                <StorefrontShippingSingleGroupSection
                  methods={projection.methods}
                  unavailableNotices={unavailableNotices}
                  currency={projection.currency}
                  methodCode={methodCode}
                  onSelectMethod={(code) => void onSelectMethod(code)}
                  horizon={singleGroupHorizon}
                  deliveryDate={deliveryDate}
                  deliveryTime={deliveryTime}
                  onSelectDate={setDeliveryDate}
                  onSelectWindow={setDeliveryTime}
                />
              )}
              {/* Notes */}
              <div className="bg-surface rounded-2xl border border-gray-200 p-4 md:p-5 shadow-sm" data-storefront-surface-role="card" data-testid="shipping-notes">
                <h3 className="text-sm md:text-base font-black text-gray-900 flex items-center gap-2 mb-3">
                  <Edit3 className="w-4 h-4 text-primary" />
                  توضیحات سفارش <span className="text-[10px] font-normal text-gray-400">(اختیاری)</span>
                </h3>
                <textarea
                  rows={2}
                  maxLength={500}
                  value={notes}
                  onChange={(e) => setNotes(e.target.value)}
                  placeholder="نکات خاص برای ارسال (مثل: زنگ واحد را بزنید، تحویل درب منزل)..."
                  className="w-full px-4 py-3 rounded-2xl text-sm bg-gray-50 border border-gray-200 outline-none resize-none focus:ring-2 focus:ring-primary"
                />
              </div>
            </div>

            <aside className="lg:col-span-1">
              <div className="lg:sticky lg:top-24 space-y-4">
                <div className="bg-surface rounded-2xl border border-gray-200 p-4 md:p-5 shadow-sm" data-storefront-surface-role="card" data-testid="shipping-summary">
                  <h3 className="text-sm md:text-base font-black text-gray-900 flex items-center gap-2 mb-4">
                    <CreditCard className="w-4 h-4 text-primary" />
                    خلاصه سفارش
                  </h3>
                  <div className="space-y-2.5 text-xs md:text-sm">
                    <div className="flex justify-between">
                      <span className="text-gray-500">تعداد کالاها</span>
                      <span className="font-bold">{toPersianDigits(projection.itemCount)}</span>
                    </div>
                    <div className="flex justify-between">
                      <span className="text-gray-500">مبلغ کالا</span>
                      <span className="font-bold" data-testid="shipping-summary-goods">
                        {capturedPreviewActive
                          ? (capturedSummary.kind === "ready"
                            ? (formatExactAmountText(capturedSummary.goodsTotalText, capturedSummary.currency, locale) ?? "—")
                            : formatOfferAmount(projection.subtotalExclusiveOfTax, projection.currency))
                          : formatOfferAmount(projection.subtotalExclusiveOfTax, projection.currency)}
                      </span>
                    </div>
                    <div className="flex justify-between">
                      <span className="text-gray-500">هزینه ارسال</span>
                      <span
                        className={`font-bold ${
                          (!capturedPreviewActive && shippingAmount === 0)
                            || (capturedSummary.kind === "ready" && capturedSummary.shippingIsZero)
                            ? "text-emerald-500"
                            : "text-gray-900"
                        }`}
                        data-testid="shipping-summary-shipping"
                      >
                        {capturedPreviewActive
                          ? (capturedSummary.kind === "ready"
                            ? (capturedSummary.shippingIsZero
                              ? (locale === "en" ? "Free" : "رایگان")
                              : (formatExactAmountText(capturedSummary.shippingTotalText, capturedSummary.currency, locale) ?? "—"))
                            : "—")
                          : shippingAmount === 0 && (isGroupedCart ? groupSelectionsByMethod.length > 0 : selectedMethod)
                            ? "رایگان"
                            : (isGroupedCart ? allGroupsHaveMethod : selectedMethod)
                              ? formatOfferAmount(shippingAmount, projection.currency)
                              : "—"}
                      </span>
                    </div>
                    {capturedPreviewActive && (capturedSummary.kind === "ready" || capturedSummary.kind === "partial") && capturedSummary.rows.length > 0 ? (
                      <div className="space-y-1.5 border-t border-dashed border-gray-200 pt-2.5 mt-1" data-testid="shipping-captured-fee-rows">
                        {capturedSummary.rows.map((row) => (
                          <div key={`captured-fee-${row.groupKey}`} className="flex justify-between gap-2 text-[11px] md:text-xs" data-testid={`shipping-captured-fee-${row.groupKey}`}>
                            <span className="text-gray-500 truncate">
                              {formatCapturedFeeRowLabel({
                                methodLabel: row.methodLabel,
                                sellerPartyId: row.sellerPartyId,
                                sellerLabelByPartyId,
                                locale,
                              })}
                            </span>
                            <span className="font-bold text-gray-800 shrink-0">
                              {formatExactAmountText(row.shippingAmountText, row.currency, locale) ?? "—"}
                            </span>
                          </div>
                        ))}
                      </div>
                    ) : null}
                    {capturedPreviewActive && capturedSummary.kind === "ready" && capturedSummary.carrierCollectTotalText ? (
                      <div className="flex justify-between text-[11px] md:text-xs" data-testid="shipping-summary-carrier-collect">
                        <span className="text-gray-500">{locale === "en" ? "Collect on delivery" : "پرداخت به پیک"}</span>
                        <span className="font-bold text-gray-800">
                          {formatExactAmountText(capturedSummary.carrierCollectTotalText, capturedSummary.currency, locale) ?? "—"}
                        </span>
                      </div>
                    ) : null}
                    {capturedPreviewActive && capturedSummary.kind === "partial" ? (
                      <p className="text-[10px] text-amber-700" data-testid="shipping-captured-summary-note">
                        {locale === "en"
                          ? "Select a delivery method for every group to see the cart shipping total."
                          : "برای دیدن جمع هزینه ارسال، روش ارسال همه گروه‌ها را انتخاب کنید."}
                      </p>
                    ) : null}
                    {capturedPreviewActive && (capturedSummary.kind === "hidden" || capturedSummary.kind === "unavailable") ? (
                      <p className="text-[10px] text-gray-500" data-testid="shipping-captured-summary-note">
                        {capturedSummary.kind === "hidden"
                          ? (locale === "en"
                            ? "Shipping amounts update after the destination quote is confirmed."
                            : "مبالغ ارسال پس از تأیید مقصد نمایش داده می‌شوند.")
                          : (locale === "en"
                            ? "Selected shipping amounts are unavailable until the current quote is valid."
                            : "مبالغ انتخاب‌شده تا معتبر بودن پاسخ ارسال نمایش داده نمی‌شوند.")}
                      </p>
                    ) : null}
                    {isGroupedCart && !capturedPreviewActive ? (
                      <div className="space-y-1.5 border-t border-dashed border-gray-200 pt-2.5 mt-1" data-testid="shipping-group-fees">
                        {groupSelectionsByMethod.map((group) => (
                          <div key={`fee-${group.key}`} className="flex justify-between gap-2 text-[11px] md:text-xs">
                            <span className="text-gray-500 truncate">
                              {group.sellerDisplayName}
                              {` — ${group.method.label}`}
                            </span>
                            <span className="font-bold text-gray-800 shrink-0">
                              {formatOfferAmount(group.method.priceAmount, projection.currency)}
                            </span>
                          </div>
                        ))}
                      </div>
                    ) : null}
                    <div className="border-t border-gray-200 pt-2.5 mt-2.5 flex justify-between">
                      <span className="text-sm font-black">قابل پرداخت</span>
                      <span className="text-base font-black text-primary" data-testid="shipping-summary-payable">
                        {capturedPreviewActive
                          ? (capturedSummary.kind === "ready"
                            ? (formatExactAmountText(capturedSummary.payableTotalText, capturedSummary.currency, locale) ?? "—")
                            : "—")
                          : formatOfferAmount(payable, projection.currency)}
                      </span>
                    </div>
                  </div>
                  <button
                    type="button"
                    disabled={!isValid || busy}
                    aria-describedby={continueBlockerText ? "shipping-continue-blocker" : undefined}
                    onClick={() => void persistAndContinue()}
                    className={`mt-4 w-full py-3.5 rounded-2xl font-black text-sm flex items-center justify-center gap-2 transition-all shadow-lg ${
                      isValid && !busy
                        ? "bg-primary text-white hover:bg-primary-strong shadow-primary/25"
                        : "bg-gray-300 text-gray-500 cursor-not-allowed"
                    }`}
                    data-testid="shipping-continue"
                  >
                    {busy ? "در حال ثبت…" : "ادامه به پرداخت"}
                    <ChevronLeft className="w-4 h-4" />
                  </button>
                  {/* TB-240-R7: دلیل کوتاهِ مالکِ غیرفعال‌بودن دکمه — همان تصمیم واحد بالا، نه چک‌لیست. */}
                  {continueBlockerText ? (
                    <p
                      id="shipping-continue-blocker"
                      className="mt-2 flex items-start gap-1.5 rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-[11px] font-bold text-amber-800"
                      data-testid="shipping-continue-blocker"
                      aria-live="polite"
                    >
                      <AlertTriangle className="w-3.5 h-3.5 shrink-0 mt-0.5" />
                      {continueBlockerText}
                    </p>
                  ) : null}
                  <div className="flex items-center justify-center gap-3 mt-3 text-[10px] text-gray-400">
                    <span className="flex items-center gap-1">
                      <Shield className="w-3 h-3" /> پرداخت امن
                    </span>
                    <span className="flex items-center gap-1">
                      <Truck className="w-3 h-3" /> ارسال با روش انتخابی شما
                    </span>
                  </div>
                </div>
              </div>
            </aside>
          </div>
        </div>
      </section>

      <StorefrontShippingNewAddressDialog
        open={showNewDialog}
        newAddress={newAddress}
        onNewAddressChange={setNewAddress}
        provinceOptions={provinceOptions}
        provinces={provinces}
        busy={busy}
        onCancel={() => setShowNewDialog(false)}
        onSubmit={() => void submitNewAddress()}
      />
    </div>
  );
}

function ShippingHero({
  itemCount,
  subtotalLabel,
  shippingDaysLabel,
}: {
  itemCount: number;
  subtotalLabel: string;
  shippingDaysLabel: string;
}) {
  const steps: { id: number; label: string; icon: typeof ShoppingBag; href: string | null }[] = [
    { id: 1, label: "سبد خرید", icon: ShoppingBag, href: "/cart" },
    { id: 2, label: "ارسال", icon: Truck, href: null },
    { id: 3, label: "پرداخت", icon: CreditCard, href: null },
  ];
  return (
    <section className="w-full bg-section-surface" data-storefront-surface-role="section">
      <div className="max-w-[1800px] mx-auto px-4 sm:px-6 pt-4 md:pt-6">
        <div className="relative overflow-hidden rounded-2xl md:rounded-3xl bg-gradient-to-l from-primary to-primary-strong min-h-[220px] md:min-h-[240px]">
          <div className="relative z-10 flex flex-col items-center justify-center text-center p-6 pt-8 md:p-10 md:pt-12">
            <span className="inline-flex items-center gap-1.5 bg-surface/15 text-white text-[10px] md:text-xs font-bold px-3 py-1.5 rounded-full mb-4">
              <Truck className="w-3.5 h-3.5" />
              اطلاعات ارسال و تحویل
            </span>
            <h1 className="text-lg md:text-3xl font-black text-white leading-snug mb-1">اطلاعات ارسال</h1>
            <p className="text-[10px] md:text-sm text-white/80">آدرس و روش ارسال خود را انتخاب کنید</p>
          </div>
        </div>
        <div className="flex items-center justify-center gap-2 md:gap-3 -mt-6 relative z-20 mb-9" data-testid="shipping-steps">
          {steps.map((s, i) => {
            const className = `flex items-center gap-1.5 md:gap-2 px-4 md:px-5 py-2.5 md:py-3 rounded-xl text-[11px] md:text-sm font-bold ${
              s.id === 2
                ? "bg-primary text-white shadow-lg shadow-primary/30"
                : s.id < 2
                  ? "bg-red-50 text-red-600 hover:bg-red-100"
                  : "bg-gray-100 text-gray-400"
            }`;
            const content = (
              <>
                <s.icon className="w-4 h-4" />
                {s.id < 2 ? <Check className="w-3.5 h-3.5" /> : null}
                {s.label}
              </>
            );
            return (
              <div key={s.id} className="flex items-center gap-2">
                {s.href ? (
                  <Link
                    href={s.href}
                    className={className}
                    data-testid={`shipping-step-${s.id}`}
                    aria-label="بازگشت به سبد خرید"
                  >
                    {content}
                  </Link>
                ) : (
                  <div className={className} data-testid={`shipping-step-${s.id}`}>
                    {content}
                  </div>
                )}
                {i < steps.length - 1 ? <ChevronLeft className="w-4 h-4 text-red-400" /> : null}
              </div>
            );
          })}
        </div>
        <div className="grid grid-cols-3 gap-1.5 md:gap-4 mb-4">
          <SummaryCard icon={ShoppingBag} value={toPersianDigits(itemCount)} label="تعداد کالا" />
          <SummaryCard icon={CreditCard} value={subtotalLabel} label="جمع کل" />
          <SummaryCard icon={Truck} value={shippingDaysLabel} label="حداقل روز تحویل" />
        </div>
      </div>
    </section>
  );
}

function SummaryCard({
  icon: Icon,
  value,
  label,
}: {
  icon: typeof ShoppingBag;
  value: string;
  label: string;
}) {
  return (
    <div className="flex items-center gap-1 md:gap-3 p-1.5 md:p-5 rounded-2xl bg-surface border border-gray-200 shadow-lg" data-storefront-surface-role="card">
      <div className="w-6 h-6 md:w-12 md:h-12 rounded-lg md:rounded-xl bg-primary/10 flex items-center justify-center shrink-0">
        <Icon className="w-3 h-3 md:w-5 md:h-5 text-primary" />
      </div>
      <div className="min-w-0">
        <p className="text-[10px] md:text-2xl font-black text-gray-900 truncate">{value}</p>
        <p className="text-[7px] md:text-xs text-gray-500 truncate">{label}</p>
      </div>
    </div>
  );
}
