/**
 * TOOBA-PROMOTION-P0 — پیش‌نمایش طراحی «مدیریت کمپین تخفیف».
 *
 * مدل ناب و مستقل از UI/شبکه/ذخیره‌سازی:
 * - هیچ DTO سرور، هیچ API client، هیچ موتور تولیدی و هیچ قاعدهٔ قیمت‌گذاری تولیدی اینجا نیست؛
 * - همهٔ اعداد fixture و درون‌حافظه‌اند و «شبیه‌سازی» فقط برای بازبینی طراحی است؛
 * - نام‌ها و مرزها از `02B-DESIGN-KERNEL.md` گرفته شده‌اند: درخت شرط نوع‌دار، مجموعهٔ reward،
 *   funding split، stacking، سقف‌ها/بودجه و money با واحد صحیح.
 *
 * هیچ متن فارسی رابط در این فایل نیست؛ فقط داده (نام الگوها) و کد. متن‌ها در `preview-i18n.ts`.
 */

import type { RegistryLocaleDefinition } from "../../../../lib/i18n/registry-locale-model.ts";
import { parseRegistryLanguages } from "../../../../lib/i18n/registry-locale-model.ts";

/* ————————————————————— زبان: رجیستری DB، نه فهرست موازی ————————————————————— */

/**
 * ردیف‌های fixture با همان شکل رجیستری زبان پایگاه‌داده (نه یک registry موازی).
 * `languageId` هویت DB است و از `language` (ISO مشتق‌شده از culture) جداست؛ جهت/تقویم از ردیف می‌آید.
 * پارس با همان تابع مشترک `parseRegistryLanguages` انجام می‌شود؛ هیچ fetch ای در پیش‌نمایش نیست.
 */
const PREVIEW_LANGUAGE_ROWS: readonly Record<string, unknown>[] = [
  {
    languageId: "lang-fa",
    code: "fa-IR",
    urlPrefix: "fa",
    culture: "fa-IR",
    direction: "rtl",
    calendarDisplay: "jalali",
    isDefault: true,
    isActive: true,
    nativeName: "فارسی",
  },
  {
    languageId: "lang-en",
    code: "en-US",
    urlPrefix: "en",
    culture: "en-US",
    direction: "ltr",
    calendarDisplay: "gregorian",
    isActive: true,
    nativeName: "English",
  },
];

export const PREVIEW_LANGUAGES: readonly RegistryLocaleDefinition[] = parseRegistryLanguages(PREVIEW_LANGUAGE_ROWS);

export function previewDefaultLanguage(): RegistryLocaleDefinition {
  return PREVIEW_LANGUAGES.find((row) => row.isDefault) ?? PREVIEW_LANGUAGES[0]!;
}

export function previewLanguageById(languageId: string): RegistryLocaleDefinition {
  return PREVIEW_LANGUAGES.find((row) => row.languageId === languageId) ?? previewDefaultLanguage();
}

/** ارز نمونه از context فروشگاه؛ در پیش‌نمایش قابل ویرایش نیست. */
export const PREVIEW_STORE_CURRENCY = "IRR";

/** ساعت مرجع ثابت برای شبیه‌سازی؛ هیچ `new Date()` در مدل نیست تا نتیجه تکرارپذیر بماند. */
export const PREVIEW_NOW_ISO = "2026-11-30T12:00:00Z";

export type PreviewLocalizedText = Readonly<Record<string, string>>;

/* ————————————————————— الگوها (۳۵ مورد) ————————————————————— */

export type PreviewPatternFamily =
  | "core-discount"
  | "quantity-bundle"
  | "shipping"
  | "coupon"
  | "gift-loyalty"
  | "funding"
  | "conflict-guard"
  | "audience-time";

export const PREVIEW_PATTERN_FAMILIES: readonly PreviewPatternFamily[] = [
  "core-discount",
  "quantity-bundle",
  "shipping",
  "coupon",
  "gift-loyalty",
  "funding",
  "conflict-guard",
  "audience-time",
];

export type PreviewPattern = {
  id: string;
  family: PreviewPatternFamily;
  titles: PreviewLocalizedText;
  /** محورهای T/C/R/S/F/L/X که این الگو تمرین می‌کند (برچسب کوتاه برای نمایش). */
  axes: string;
};

export const PREVIEW_PATTERNS: readonly PreviewPattern[] = [
  { id: "P01", family: "core-discount", axes: "PercentageOff", titles: { "lang-fa": "درصدی", "lang-en": "Percentage discount" } },
  { id: "P02", family: "core-discount", axes: "FixedAmountOff", titles: { "lang-fa": "مبلغ ثابت", "lang-en": "Fixed amount off" } },
  { id: "P03", family: "core-discount", axes: "SetPrice", titles: { "lang-fa": "قیمت ویژه", "lang-en": "Set price" } },
  { id: "P04", family: "quantity-bundle", axes: "quantity threshold + benefit", titles: { "lang-fa": "حجمی", "lang-en": "Quantity threshold benefit" } },
  { id: "P05", family: "quantity-bundle", axes: "TierSchedule Quantity · AllUnits", titles: { "lang-fa": "پلکانی تعدادی", "lang-en": "Quantity tier (all-units)" } },
  { id: "P06", family: "quantity-bundle", axes: "TierSchedule Subtotal · AllUnits", titles: { "lang-fa": "پلکانی مبلغی", "lang-en": "Subtotal tier" } },
  { id: "P07", family: "quantity-bundle", axes: "TierSchedule Subtotal · Marginal", titles: { "lang-fa": "پلکانی تجمعی", "lang-en": "Marginal tier" } },
  { id: "P08", family: "gift-loyalty", axes: "GiftProduct · same Offer", titles: { "lang-fa": "هدیه مشابه", "lang-en": "Same-offer gift" } },
  { id: "P09", family: "gift-loyalty", axes: "GiftProduct · distinct Offer", titles: { "lang-fa": "هدیه متفاوت", "lang-en": "Distinct gift offer" } },
  { id: "P10", family: "gift-loyalty", axes: "GiftBundle", titles: { "lang-fa": "پک هدیه", "lang-en": "Gift bundle" } },
  { id: "P11", family: "gift-loyalty", axes: "GiftChoice · limited selection", titles: { "lang-fa": "انتخاب هدیه", "lang-en": "Gift choice" } },
  { id: "P12", family: "quantity-bundle", axes: "TierSchedule Repetition + cap", titles: { "lang-fa": "تکرارشونده", "lang-en": "Repetition with cap" } },
  { id: "P13", family: "quantity-bundle", axes: "distinct qualifying groups · line.All", titles: { "lang-fa": "خرید ترکیبی", "lang-en": "Mixed purchase groups" } },
  { id: "P14", family: "quantity-bundle", axes: "SetPrice · bundle selector", titles: { "lang-fa": "قیمت ویژه بسته", "lang-en": "Bundle set price" } },
  { id: "P15", family: "quantity-bundle", axes: "RewardSelector · lowest eligible unit", titles: { "lang-fa": "ارزان‌ترین رایگان", "lang-en": "Cheapest eligible free" } },
  { id: "P16", family: "quantity-bundle", axes: "RewardSelector · nth unit", titles: { "lang-fa": "محصول دوم", "lang-en": "Nth eligible unit" } },
  { id: "P17", family: "audience-time", axes: "History · first order", titles: { "lang-fa": "خرید اول", "lang-en": "First order" } },
  { id: "P18", family: "audience-time", axes: "History · order count", titles: { "lang-fa": "خرید چندم", "lang-en": "Nth order" } },
  { id: "P19", family: "gift-loyalty", axes: "Party · membership tier", titles: { "lang-fa": "وفاداری", "lang-en": "Loyalty tier" } },
  { id: "P20", family: "audience-time", axes: "History · last eligible purchase", titles: { "lang-fa": "مشتری غیرفعال", "lang-en": "Inactive customer" } },
  { id: "P21", family: "audience-time", axes: "History · paid net spend window", titles: { "lang-fa": "سابقه خرید", "lang-en": "Paid net spend history" } },
  { id: "P22", family: "funding", axes: "FundingShare · seller + platform", titles: { "lang-fa": "مشارکتی", "lang-en": "Co-funded" } },
  { id: "P23", family: "coupon", axes: "Trigger · coupon + limits", titles: { "lang-fa": "کد تخفیف", "lang-en": "Coupon trigger" } },
  { id: "P24", family: "shipping", axes: "ShippingDiscount 100%", titles: { "lang-fa": "ارسال رایگان", "lang-en": "Free shipping" } },
  { id: "P25", family: "shipping", axes: "ShippingDiscount rate/amount", titles: { "lang-fa": "تخفیف ارسال", "lang-en": "Shipping discount" } },
  { id: "P26", family: "audience-time", axes: "Time · window", titles: { "lang-fa": "زمانی", "lang-en": "Scheduled window" } },
  { id: "P27", family: "audience-time", axes: "window + unit quota + reservation", titles: { "lang-fa": "فروش لحظه‌ای", "lang-en": "Flash sale with quota" } },
  { id: "P28", family: "audience-time", axes: "Geography · verified destination", titles: { "lang-fa": "جغرافیایی", "lang-en": "Verified destination" } },
  { id: "P29", family: "audience-time", axes: "Context · channel", titles: { "lang-fa": "کانال فروش", "lang-en": "Sales channel" } },
  { id: "P30", family: "audience-time", axes: "Payment · verified method", titles: { "lang-fa": "روش پرداخت", "lang-en": "Payment method" } },
  { id: "P31", family: "audience-time", axes: "Party · customer/group selector", titles: { "lang-fa": "اختصاصی", "lang-en": "Targeted customer or group" } },
  { id: "P32", family: "gift-loyalty", axes: "deferred Wallet obligation", titles: { "lang-fa": "Cashback", "lang-en": "Cashback" } },
  { id: "P33", family: "gift-loyalty", axes: "deferred points obligation", titles: { "lang-fa": "امتیاز وفاداری", "lang-en": "Loyalty points" } },
  { id: "P34", family: "gift-loyalty", axes: "referral eligibility + benefit", titles: { "lang-fa": "معرفی مشتری", "lang-en": "Referral" } },
  { id: "P35", family: "conflict-guard", axes: "multiple benefits + stacking/funding", titles: { "lang-fa": "ترکیبی", "lang-en": "Combined benefits" } },
];

export function previewPattern(patternId: string): PreviewPattern | undefined {
  return PREVIEW_PATTERNS.find((pattern) => pattern.id === patternId);
}

/* ————————————————————— زبان رابط (برچسب پیش‌نمایش) ————————————————————— */

/**
 * زبان رابط فقط انتخاب برچسب است؛ رجیستری زبان همان ردیف‌های DB است که با
 * `parseRegistryLanguages` پارس شده‌اند. هیچ فهرست زبان موازی ساخته نمی‌شود.
 */
export const PREVIEW_INTERFACE_LOCALES = ["fa", "en"] as const;
export type PreviewLocale = (typeof PREVIEW_INTERFACE_LOCALES)[number];

export function previewLocaleLanguageId(locale: PreviewLocale): string {
  return locale === "fa" ? "lang-fa" : "lang-en";
}

/** جهت از ردیف رجیستری می‌آید، نه از کد زبان. */
export function previewDirection(locale: PreviewLocale): "rtl" | "ltr" {
  return previewLanguageById(previewLocaleLanguageId(locale)).direction === "ltr" ? "ltr" : "rtl";
}

/** متن localized با fallback صریح به زبان پیش‌فرض رجیستری؛ هرگز متن جعلی ساخته نمی‌شود. */
export function previewTextFor(text: PreviewLocalizedText, languageId: string): string {
  const direct = text[languageId];
  if (direct !== undefined && direct.trim().length > 0) return direct;
  const fallbackId = previewDefaultLanguage().languageId;
  const fallback = fallbackId ? text[fallbackId] : undefined;
  if (fallback !== undefined && fallback.trim().length > 0) return fallback;
  return "";
}

/* ————————————————————— پول و نرخ ————————————————————— */

/**
 * همهٔ مبالغ در واحد صحیح (minor unit) نگه داشته می‌شوند؛ هیچ float در مسیر محاسبه نیست.
 * نرخ درصد به basis point (۰..۱۰۰۰۰) است، معادل decimal rate در kernel با دقت ۴ رقم.
 */
export type PreviewFundedAmounts = { platformMinor: number; sellerMinor: number; partnerMinor: number };

export type PreviewFundingSplit = { platformBps: number; sellerBps: number; partnerBps: number };

export const PREVIEW_FUNDING_FULL_BPS = 10000;

export function previewFundingTotalBps(split: PreviewFundingSplit): number {
  return split.platformBps + split.sellerBps + split.partnerBps;
}

export function previewFundingIsValid(split: PreviewFundingSplit): boolean {
  return (
    [split.platformBps, split.sellerBps, split.partnerBps].every((value) => Number.isInteger(value) && value >= 0 && value <= PREVIEW_FUNDING_FULL_BPS) &&
    previewFundingTotalBps(split) === PREVIEW_FUNDING_FULL_BPS
  );
}

/** گرد کردن نیمه‌دور از صفر روی واحد صحیح؛ تنها سیاست گردکردن مسیر تخفیف. */
export function previewRoundMinor(value: number): number {
  return value >= 0 ? Math.floor(value + 0.5) : Math.ceil(value - 0.5);
}

/** نرخ روی مبلغ؛ ورودی/خروجی واحد صحیح. */
export function previewApplyRate(amountMinor: number, bps: number): number {
  if (!Number.isFinite(amountMinor) || !Number.isFinite(bps) || amountMinor <= 0 || bps <= 0) return 0;
  return previewRoundMinor((amountMinor * bps) / PREVIEW_FUNDING_FULL_BPS);
}

/**
 * تخصیص یک مبلغ صحیح روی وزن‌ها با largest-remainder؛
 * جمع خروجی همیشه دقیقاً برابر `amountMinor` است (بدون ریال گم‌شده).
 */
export function previewAllocate(amountMinor: number, weights: readonly number[]): number[] {
  const total = weights.reduce((sum, weight) => sum + Math.max(0, weight), 0);
  if (amountMinor <= 0 || weights.length === 0 || total <= 0) return weights.map(() => 0);
  const shares = weights.map((weight) => Math.max(0, weight));
  const raw = shares.map((weight) => (amountMinor * weight) / total);
  const floors = raw.map((value) => Math.floor(value));
  let remainder = amountMinor - floors.reduce((sum, value) => sum + value, 0);
  const order = raw
    .map((value, index) => ({ index, fraction: value - Math.floor(value) }))
    .sort((a, b) => b.fraction - a.fraction || a.index - b.index);
  const result = [...floors];
  for (const item of order) {
    if (remainder <= 0) break;
    result[item.index] += 1;
    remainder -= 1;
  }
  return result;
}

/** تبدیل benefit به سه سهم تأمین‌کننده با همان largest-remainder. */
export function previewSplitFunding(amountMinor: number, split: PreviewFundingSplit): PreviewFundedAmounts {
  const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(amountMinor, [
    split.platformBps,
    split.sellerBps,
    split.partnerBps,
  ]);
  return { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
}

export function previewAddFunding(a: PreviewFundedAmounts, b: PreviewFundedAmounts): PreviewFundedAmounts {
  return {
    platformMinor: a.platformMinor + b.platformMinor,
    sellerMinor: a.sellerMinor + b.sellerMinor,
    partnerMinor: a.partnerMinor + b.partnerMinor,
  };
}

export const PREVIEW_ZERO_FUNDING: PreviewFundedAmounts = { platformMinor: 0, sellerMinor: 0, partnerMinor: 0 };

/* ————————————————————— درخت شرط نوع‌دار ————————————————————— */

export type PreviewFactFamily = "target" | "context" | "party" | "history" | "money" | "logistics" | "payment" | "time" | "trigger";
export type PreviewFactField =
  | "offerId"
  | "variantId"
  | "categoryId"
  | "brandId"
  | "sellerPartyId"
  | "market"
  | "salesChannel"
  | "currency"
  | "customerSegment"
  | "membershipTier"
  | "organizationPartyId"
  | "firstPurchase"
  | "lifetimeOrderCount"
  | "lifetimeSpend"
  | "cartSubtotal"
  | "itemCount"
  | "quantity"
  | "shippingMethod"
  | "paymentMethod"
  | "couponCode"
  | "dayOfWeek";

export type PreviewFactFieldType = "set" | "number" | "boolean" | "enum";

export type PreviewFactFieldMeta = {
  id: PreviewFactField;
  family: PreviewFactFamily;
  valueType: PreviewFactFieldType;
  /** واحد نمایش مقدار عددی؛ فقط برای کمک به ویرایشگر. */
  unit: "money" | "count" | null;
};

export const PREVIEW_FACT_FIELDS: readonly PreviewFactFieldMeta[] = [
  { id: "offerId", family: "target", valueType: "set", unit: null },
  { id: "variantId", family: "target", valueType: "set", unit: null },
  { id: "categoryId", family: "target", valueType: "set", unit: null },
  { id: "brandId", family: "target", valueType: "set", unit: null },
  { id: "sellerPartyId", family: "target", valueType: "set", unit: null },
  { id: "market", family: "context", valueType: "enum", unit: null },
  { id: "salesChannel", family: "context", valueType: "enum", unit: null },
  { id: "currency", family: "context", valueType: "enum", unit: null },
  { id: "customerSegment", family: "party", valueType: "enum", unit: null },
  { id: "membershipTier", family: "party", valueType: "enum", unit: null },
  { id: "organizationPartyId", family: "party", valueType: "set", unit: null },
  { id: "firstPurchase", family: "history", valueType: "boolean", unit: null },
  { id: "lifetimeOrderCount", family: "history", valueType: "number", unit: "count" },
  { id: "lifetimeSpend", family: "history", valueType: "number", unit: "money" },
  { id: "cartSubtotal", family: "money", valueType: "number", unit: "money" },
  { id: "itemCount", family: "money", valueType: "number", unit: "count" },
  { id: "quantity", family: "money", valueType: "number", unit: "count" },
  { id: "shippingMethod", family: "logistics", valueType: "enum", unit: null },
  { id: "paymentMethod", family: "payment", valueType: "enum", unit: null },
  { id: "couponCode", family: "trigger", valueType: "set", unit: null },
  { id: "dayOfWeek", family: "time", valueType: "enum", unit: null },
];

export function previewFieldMeta(field: PreviewFactField): PreviewFactFieldMeta {
  return PREVIEW_FACT_FIELDS.find((meta) => meta.id === field) ?? PREVIEW_FACT_FIELDS[0]!;
}

export type PreviewPredicateOperator = "in" | "notIn" | "gte" | "lte" | "between" | "eq" | "notEq" | "isTrue" | "isFalse";

export function previewOperatorsFor(field: PreviewFactField): readonly PreviewPredicateOperator[] {
  const type = previewFieldMeta(field).valueType;
  if (type === "set") return ["in", "notIn"];
  if (type === "number") return ["gte", "lte", "between"];
  if (type === "boolean") return ["isTrue", "isFalse"];
  return ["eq", "notEq"];
}

export type PreviewPredicateValue =
  | { kind: "set"; values: string[] }
  | { kind: "number"; from: number | null; to: number | null }
  | { kind: "boolean"; value: boolean }
  | { kind: "enum"; value: string };

/** دامنهٔ ارزیابی برگ؛ بدون اعلام صریح منتشرشدنی نیست. */
export type PreviewEvalScope = "cart" | "line" | "lineAny" | "lineAll" | "shippingGroup" | "giftSet";

export type PreviewPredicate = {
  kind: "predicate";
  id: string;
  field: PreviewFactField;
  operator: PreviewPredicateOperator;
  value: PreviewPredicateValue;
  /** پیش‌فرض cart؛ برای شرط‌های سطری باید صریح باشد. */
  scope?: PreviewEvalScope;
};

export type PreviewConditionOperator = "all" | "any" | "not";

export type PreviewConditionGroup = {
  kind: "group";
  id: string;
  operator: PreviewConditionOperator;
  children: PreviewConditionNode[];
};

export type PreviewConditionNode = PreviewConditionGroup | PreviewPredicate;

/** سقف‌های kernel: عمق ≤ ۸ و تعداد گره ≤ ۲۵۶. */
export const PREVIEW_TREE_MAX_DEPTH = 8;
export const PREVIEW_TREE_MAX_NODES = 256;

export function previewDefaultValue(field: PreviewFactField): PreviewPredicateValue {
  const type = previewFieldMeta(field).valueType;
  if (type === "set") return { kind: "set", values: [] };
  if (type === "number") return { kind: "number", from: null, to: null };
  if (type === "boolean") return { kind: "boolean", value: true };
  return { kind: "enum", value: "" };
}

export function previewNewPredicate(field: PreviewFactField, id: string): PreviewPredicate {
  const operators = previewOperatorsFor(field);
  return { kind: "predicate", id, field, operator: operators[0]!, value: previewDefaultValue(field) };
}

export function previewNewGroup(id: string, operator: PreviewConditionOperator = "all", children: PreviewConditionNode[] = []): PreviewConditionGroup {
  return { kind: "group", id, operator, children };
}

/** شناسهٔ گره بعدی، قطعی و مستقل از شمارندهٔ جهانی. */
export function previewNextNodeId(root: PreviewConditionNode, prefix = "n"): string {
  const ids = new Set<string>();
  previewWalk(root, (node) => ids.add(node.id));
  let index = ids.size + 1;
  while (ids.has(`${prefix}-${index}`)) index += 1;
  return `${prefix}-${index}`;
}

export function previewWalk(node: PreviewConditionNode, visit: (node: PreviewConditionNode, depth: number) => void, depth = 1): void {
  visit(node, depth);
  if (node.kind === "group") {
    for (const child of node.children) previewWalk(child, visit, depth + 1);
  }
}

export function previewFindNode(root: PreviewConditionNode, id: string): PreviewConditionNode | null {
  let found: PreviewConditionNode | null = null;
  previewWalk(root, (node) => {
    if (node.id === id) found = node;
  });
  return found;
}

export function previewAddChild(root: PreviewConditionNode, parentId: string, child: PreviewConditionNode): PreviewConditionNode {
  if (root.kind !== "group") return root;
  if (root.id === parentId) return { ...root, children: [...root.children, child] };
  return { ...root, children: root.children.map((node) => previewAddChild(node, parentId, child)) };
}

/** حذف گره؛ ریشه هرگز حذف نمی‌شود. */
export function previewRemoveNode(root: PreviewConditionNode, id: string): PreviewConditionNode {
  if (root.kind !== "group" || root.id === id) return root;
  return {
    ...root,
    children: root.children
      .filter((child) => child.id !== id)
      .map((child) => previewRemoveNode(child, id)),
  };
}

export function previewReplaceNode(root: PreviewConditionNode, id: string, next: PreviewConditionNode): PreviewConditionNode {
  if (root.id === id) return next;
  if (root.kind !== "group") return root;
  return { ...root, children: root.children.map((child) => previewReplaceNode(child, id, next)) };
}

/**
 * «تودرتو کردن»: گره را داخل یک گروه تازه با عملگر دلخواه می‌گذارد (nest).
 * اگر گره ریشه باشد، همان گروه تازه ریشه می‌شود و گره فرزندش.
 */
export function previewWrapNode(root: PreviewConditionNode, id: string, operator: PreviewConditionOperator, groupId: string): PreviewConditionNode {
  const target = previewFindNode(root, id);
  if (!target) return root;
  const wrapped = previewNewGroup(groupId, operator, [target]);
  return previewReplaceNode(root, id, wrapped);
}

/** برداشتن یک سطح گروه: فرزندان جای گروه می‌نشینند (unwrap). */
export function previewUnwrapNode(root: PreviewConditionNode, id: string): PreviewConditionNode {
  const target = previewFindNode(root, id);
  if (!target || target.kind !== "group" || target.id === root.id) return root;
  if (root.kind !== "group") return root;
  const children: PreviewConditionNode[] = [];
  for (const child of root.children) {
    if (child.id === id && child.kind === "group") children.push(...child.children);
    else children.push(previewUnwrapNode(child, id));
  }
  return { ...root, children };
}

export type PreviewTreeStats = {
  depth: number;
  nodeCount: number;
  groupCount: number;
  predicateCount: number;
  emptyGroupIds: string[];
  notArityIds: string[];
};

export function previewTreeStats(root: PreviewConditionNode): PreviewTreeStats {
  const stats: PreviewTreeStats = { depth: 0, nodeCount: 0, groupCount: 0, predicateCount: 0, emptyGroupIds: [], notArityIds: [] };
  previewWalk(root, (node, depth) => {
    stats.depth = Math.max(stats.depth, depth);
    stats.nodeCount += 1;
    if (node.kind === "group") {
      stats.groupCount += 1;
      if (node.children.length === 0) stats.emptyGroupIds.push(node.id);
      if (node.operator === "not" && node.children.length !== 1) stats.notArityIds.push(node.id);
    } else {
      stats.predicateCount += 1;
    }
  });
  return stats;
}

export type PreviewTreeIssueCode =
  | "empty-group"
  | "not-arity"
  | "depth-exceeded"
  | "node-limit"
  | "missing-value"
  | "invalid-range";

export type PreviewTreeIssue = { nodeId: string; code: PreviewTreeIssueCode };

function previewPredicateIssue(predicate: PreviewPredicate): PreviewTreeIssueCode | null {
  const type = previewFieldMeta(predicate.field).valueType;
  if (type === "set" && predicate.value.kind === "set" && predicate.value.values.filter((value) => value.trim()).length === 0) {
    return "missing-value";
  }
  if (type === "number" && predicate.value.kind === "number") {
    const { from, to } = predicate.value;
    if (from === null && to === null) return "missing-value";
    if (predicate.operator === "between" && from !== null && to !== null && from > to) return "invalid-range";
    if (predicate.operator === "gte" && from === null) return "missing-value";
    if (predicate.operator === "lte" && to === null) return "missing-value";
  }
  if (type === "enum" && predicate.value.kind === "enum" && predicate.value.value.trim() === "") return "missing-value";
  return null;
}

/** اعتبارسنجی انتشار-محور: خالی‌بودن گروه، arity در Not، عمق و سقف گره. */
export function previewTreeIssues(root: PreviewConditionNode): PreviewTreeIssue[] {
  const issues: PreviewTreeIssue[] = [];
  const stats = previewTreeStats(root);
  if (stats.depth > PREVIEW_TREE_MAX_DEPTH) issues.push({ nodeId: root.id, code: "depth-exceeded" });
  if (stats.nodeCount > PREVIEW_TREE_MAX_NODES) issues.push({ nodeId: root.id, code: "node-limit" });
  for (const id of stats.emptyGroupIds) issues.push({ nodeId: id, code: "empty-group" });
  for (const id of stats.notArityIds) issues.push({ nodeId: id, code: "not-arity" });
  previewWalk(root, (node) => {
    if (node.kind !== "predicate") return;
    const code = previewPredicateIssue(node);
    if (code) issues.push({ nodeId: node.id, code });
  });
  return issues;
}

export function previewTreeIsValid(root: PreviewConditionNode): boolean {
  return previewTreeIssues(root).length === 0;
}

/* ————————————————————— واقعیت‌های ارزیابی ————————————————————— */

export type PreviewFacts = {
  offerIds: readonly string[];
  variantIds: readonly string[];
  categoryIds: readonly string[];
  brandIds: readonly string[];
  sellerPartyIds: readonly string[];
  organizationPartyIds: readonly string[];
  couponCodes: readonly string[];
  market: string;
  salesChannel: string;
  currency: string;
  customerSegment: string;
  membershipTier: string;
  firstPurchase: boolean;
  lifetimeOrderCount: number;
  lifetimeSpendMinor: number;
  cartSubtotalMinor: number;
  itemCount: number;
  quantity: number;
  shippingMethod: string;
  paymentMethod: string;
  dayOfWeek: string;
  /** واقعیت‌هایی که در شبیه‌سازی نامعلوم اعلام شده‌اند؛ نتیجهشان هرگز «درست» نیست. */
  unknownFields?: readonly PreviewFactField[];
  /** نمای سطری برای دامنه‌های line/lineAny/lineAll. */
  lines?: readonly PreviewLineFacts[];
};

export type PreviewLineFacts = {
  offerId: string;
  variantId: string;
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  quantity: number;
  lineSubtotalMinor: number;
};

function previewFactsForLine(facts: PreviewFacts, line: PreviewLineFacts): PreviewFacts {
  return {
    ...facts,
    offerIds: [line.offerId],
    variantIds: [line.variantId],
    categoryIds: line.categoryId ? [line.categoryId] : [],
    brandIds: line.brandId ? [line.brandId] : [],
    sellerPartyIds: line.sellerPartyId ? [line.sellerPartyId] : [],
    quantity: line.quantity,
    cartSubtotalMinor: line.lineSubtotalMinor,
  };
}

export type PreviewTruth = "true" | "false" | "unknown";

export type PreviewPredicateEvidence = { nodeId: string; field: PreviewFactField; matched: boolean; truth: PreviewTruth };

export type PreviewTreeEvaluation = { matched: boolean; truth: PreviewTruth; evidence: PreviewPredicateEvidence[] };

/** هر واقعیت می‌تواند نامعلوم باشد؛ نامعلوم هرگز مجوز تخفیف نیست. */
function previewFactIsUnknown(facts: PreviewFacts, field: PreviewFactField): boolean {
  return (facts.unknownFields ?? []).includes(field);
}

/** نیتمان Kleene: خروجی نامعلوم تا وقتی تصمیم قطعی نشده باقی می‌ماند. */
export function previewNegate(truth: PreviewTruth): PreviewTruth {
  if (truth === "unknown") return "unknown";
  return truth === "true" ? "false" : "true";
}

function previewAll(truths: readonly PreviewTruth[]): PreviewTruth {
  if (truths.some((t) => t === "false")) return "false";
  if (truths.some((t) => t === "unknown")) return "unknown";
  return "true";
}

function previewAny(truths: readonly PreviewTruth[]): PreviewTruth {
  if (truths.some((t) => t === "true")) return "true";
  if (truths.some((t) => t === "unknown")) return "unknown";
  return "false";
}

function previewNumericFact(facts: PreviewFacts, field: PreviewFactField): number {
  switch (field) {
    case "lifetimeOrderCount":
      return facts.lifetimeOrderCount;
    case "lifetimeSpend":
      return facts.lifetimeSpendMinor;
    case "cartSubtotal":
      return facts.cartSubtotalMinor;
    case "itemCount":
      return facts.itemCount;
    case "quantity":
      return facts.quantity;
    default:
      return 0;
  }
}

function previewSetFact(facts: PreviewFacts, field: PreviewFactField): readonly string[] {
  switch (field) {
    case "offerId":
      return facts.offerIds;
    case "variantId":
      return facts.variantIds;
    case "categoryId":
      return facts.categoryIds;
    case "brandId":
      return facts.brandIds;
    case "sellerPartyId":
      return facts.sellerPartyIds;
    case "organizationPartyId":
      return facts.organizationPartyIds;
    case "couponCode":
      return facts.couponCodes;
    default:
      return [];
  }
}

function previewEnumFact(facts: PreviewFacts, field: PreviewFactField): string {
  switch (field) {
    case "market":
      return facts.market;
    case "salesChannel":
      return facts.salesChannel;
    case "currency":
      return facts.currency;
    case "customerSegment":
      return facts.customerSegment;
    case "membershipTier":
      return facts.membershipTier;
    case "shippingMethod":
      return facts.shippingMethod;
    case "paymentMethod":
      return facts.paymentMethod;
    case "dayOfWeek":
      return facts.dayOfWeek;
    default:
      return "";
  }
}

export function previewEvaluatePredicate(predicate: PreviewPredicate, facts: PreviewFacts): PreviewTruth {
  if (previewFactIsUnknown(facts, predicate.field)) return "unknown";
  const type = previewFieldMeta(predicate.field).valueType;
  if (type === "set") {
    const fact = previewSetFact(facts, predicate.field);
    if (predicate.value.kind !== "set") return "false";
    const wanted = predicate.value.values.map((value) => value.trim()).filter(Boolean);
    if (wanted.length === 0) return "false";
    const hit = wanted.some((value) => fact.includes(value));
    return (predicate.operator === "notIn" ? !hit : hit) ? "true" : "false";
  }
  if (type === "boolean") {
    const fact = predicate.field === "firstPurchase" ? facts.firstPurchase : false;
    const wanted = predicate.operator === "isFalse" ? false : true;
    return fact === wanted ? "true" : "false";
  }
  if (type === "enum") {
    if (predicate.value.kind !== "enum") return "false";
    const hit = previewEnumFact(facts, predicate.field) === predicate.value.value;
    return (predicate.operator === "notEq" ? !hit : hit) ? "true" : "false";
  }
  if (predicate.value.kind !== "number") return "false";
  const fact = previewNumericFact(facts, predicate.field);
  const { from, to } = predicate.value;
  if (predicate.operator === "gte") return from !== null && fact >= from ? "true" : "false";
  if (predicate.operator === "lte") return to !== null && fact <= to ? "true" : "false";
  if (predicate.operator === "between") {
    if (from !== null && fact < from) return "false";
    if (to !== null && fact > to) return "false";
    return from !== null || to !== null ? "true" : "false";
  }
  return "false";
}

const PREVIEW_LINE_SCOPES: readonly PreviewEvalScope[] = ["line", "lineAny", "lineAll"];

/**
 * برگ را در دامنهٔ اعلام‌شده‌اش می‌سنجد. دامنهٔ سطری روی هر خط جدا ارزیابی می‌شود و
 * با همان سه‌مقداری ترکیب می‌گردد؛ سبد بدون خط هرگز «درست» نمی‌شود (نه حتی به‌طور خلأیی).
 */
export function previewEvaluateScopedPredicate(predicate: PreviewPredicate, facts: PreviewFacts): PreviewTruth {
  const scope = predicate.scope ?? "cart";
  if (!PREVIEW_LINE_SCOPES.includes(scope)) return previewEvaluatePredicate(predicate, facts);
  const lines = facts.lines ?? [];
  if (lines.length === 0) return "false";
  const truths = lines.map((line) => previewEvaluatePredicate(predicate, previewFactsForLine(facts, line)));
  return scope === "lineAll" ? previewAll(truths) : previewAny(truths);
}

/**
 * ارزیابی سه‌مقداری درخت: All = همه، Any = حداقل یکی، Not = نقیض تنها فرزند.
 * گروه خالی یا Not با arity نامعتبر «نامطابق» است تا هرگز به‌طور تصادفی تخفیف ندهد.
 * Not(unknown) = unknown و فقط «درست» صلاحیت می‌آورد.
 */
export function previewEvaluateTree(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  if (node.kind === "predicate") {
    const truth = previewEvaluateScopedPredicate(node, facts);
    const matched = truth === "true";
    return { matched, truth, evidence: [{ nodeId: node.id, field: node.field, matched, truth }] };
  }
  if (node.children.length === 0) return { matched: false, truth: "false", evidence: [] };
  if (node.operator === "not") {
    if (node.children.length !== 1) return { matched: false, truth: "false", evidence: [] };
    const inner = previewEvaluateTree(node.children[0]!, facts);
    const truth = previewNegate(inner.truth);
    return { matched: truth === "true", truth, evidence: inner.evidence };
  }
  const parts = node.children.map((child) => previewEvaluateTree(child, facts));
  const evidence = parts.flatMap((part) => part.evidence);
  const truth = node.operator === "all"
    ? previewAll(parts.map((part) => part.truth))
    : previewAny(parts.map((part) => part.truth));
  return { matched: truth === "true", truth, evidence };
}

/* ————————————————————— سبد نمونه و انتخاب‌گر خط ————————————————————— */

export type PreviewCartLine = {
  id: string;
  offerId: string;
  variantId: string;
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  unitPriceMinor: number;
  quantity: number;
  titles: PreviewLocalizedText;
};

export type PreviewCartFixture = {
  id: string;
  titles: PreviewLocalizedText;
  lines: PreviewCartLine[];
  shippingCostMinor: number;
  shippingMethod: string;
  paymentMethod: string;
  market: string;
  salesChannel: string;
  customerSegment: string;
  membershipTier: string;
  firstPurchase: boolean;
  lifetimeOrderCount: number;
  lifetimeSpendMinor: number;
  dayOfWeek: string;
  organizationPartyIds: readonly string[];
  couponCode: string | null;
};

export function previewLineTotal(line: PreviewCartLine): number {
  return line.unitPriceMinor * line.quantity;
}

export function previewCartSubtotal(cart: PreviewCartFixture): number {
  return cart.lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
}

export function previewCartFacts(cart: PreviewCartFixture, couponCode: string | null): PreviewFacts {
  const offers = [...new Set(cart.lines.map((line) => line.offerId))];
  const variants = [...new Set(cart.lines.map((line) => line.variantId))];
  const categories = [...new Set(cart.lines.map((line) => line.categoryId))];
  const brands = [...new Set(cart.lines.map((line) => line.brandId))];
  const sellers = [...new Set(cart.lines.map((line) => line.sellerPartyId))];
  const coupons = couponCode ? [couponCode.trim().toUpperCase()] : [];
  return {
    offerIds: offers,
    variantIds: variants,
    categoryIds: categories,
    brandIds: brands,
    sellerPartyIds: sellers,
    organizationPartyIds: cart.organizationPartyIds,
    couponCodes: coupons,
    market: cart.market,
    salesChannel: cart.salesChannel,
    currency: PREVIEW_STORE_CURRENCY,
    customerSegment: cart.customerSegment,
    membershipTier: cart.membershipTier,
    firstPurchase: cart.firstPurchase,
    lifetimeOrderCount: cart.lifetimeOrderCount,
    lifetimeSpendMinor: cart.lifetimeSpendMinor,
    cartSubtotalMinor: previewCartSubtotal(cart),
    itemCount: cart.lines.length,
    quantity: cart.lines.reduce((sum, line) => sum + line.quantity, 0),
    shippingMethod: cart.shippingMethod,
    paymentMethod: cart.paymentMethod,
    dayOfWeek: cart.dayOfWeek,
  };
}

export type PreviewSelectionMode = "all" | "include" | "exclude";

/**
 * انتخاب خط: یا همه، یا فهرست مستقیم، یا فیلتر شرطی، یا استثنا از یک مبنا.
 * `excludeIds` روی هر مبنا اعمال می‌شود و مقدم بر آن است (حذف همیشه می‌برد).
 */
export type PreviewLineSelector =
  | { kind: "all"; excludeIds?: string[] }
  | { kind: "offer"; ids: string[]; excludeIds?: string[] }
  | { kind: "category"; ids: string[]; excludeIds?: string[] }
  | { kind: "brand"; ids: string[]; excludeIds?: string[] }
  | { kind: "seller"; ids: string[]; excludeIds?: string[] }
  | { kind: "condition"; tree: PreviewConditionNode; excludeIds?: string[] };

export function previewSelectLines(
  selector: PreviewLineSelector,
  lines: readonly PreviewCartLine[],
  facts?: PreviewFacts,
): PreviewCartLine[] {
  const excluded = new Set((selector.excludeIds ?? []).map((id) => id.trim()).filter(Boolean));
  const base = lines.filter((line) => !excluded.has(line.offerId) && !excluded.has(line.variantId));
  if (selector.kind === "all") return base;
  if (selector.kind === "condition") {
    return base.filter((line) => {
      const lineFacts = previewFactsForLine(facts ?? previewNeutralFacts(), previewLineFactsOf(line));
      return previewEvaluateTree(selector.tree, lineFacts).truth === "true";
    });
  }
  const ids = selector.ids.map((id) => id.trim()).filter(Boolean);
  if (ids.length === 0) return [];
  return base.filter((line) => {
    if (selector.kind === "offer") return ids.includes(line.offerId);
    if (selector.kind === "category") return ids.includes(line.categoryId);
    if (selector.kind === "brand") return ids.includes(line.brandId);
    return ids.includes(line.sellerPartyId);
  });
}

/** نمای سطری یک خط سبد. */
export function previewLineFactsOf(line: PreviewCartLine): PreviewLineFacts {
  return {
    offerId: line.offerId,
    variantId: line.variantId,
    categoryId: line.categoryId,
    brandId: line.brandId,
    sellerPartyId: line.sellerPartyId,
    quantity: line.quantity,
    lineSubtotalMinor: previewLineTotal(line),
  };
}

/** واقعیت‌های خنثی برای ارزیابی مستقل یک خط؛ هیچ مقدار کسب‌وکاری فرض نمی‌شود. */
export function previewNeutralFacts(): PreviewFacts {
  return {
    offerIds: [],
    variantIds: [],
    categoryIds: [],
    brandIds: [],
    sellerPartyIds: [],
    market: "",
    salesChannel: "",
    currency: "IRR",
    customerSegment: "",
    membershipTier: "",
    organizationPartyIds: [],
    firstPurchase: false,
    lifetimeOrderCount: 0,
    lifetimeSpendMinor: 0,
    cartSubtotalMinor: 0,
    itemCount: 0,
    quantity: 0,
    shippingMethod: "",
    paymentMethod: "",
    dayOfWeek: "",
    couponCodes: [],
  };
}

/* ————————————————————— Reward set ————————————————————— */

export type PreviewRewardKind =
  | "line-percentage"
  | "line-fixed"
  | "line-target-price"
  | "cart-fixed"
  | "cart-percentage"
  | "quantity-tier"
  | "spend-tier"
  | "nth-item"
  | "gift-line"
  | "bundle-price"
  | "shipping"
  | "deferred-credit"
  | "loyalty-points"
  | "referral";

export const PREVIEW_REWARD_KINDS: readonly PreviewRewardKind[] = [
  "line-percentage",
  "line-fixed",
  "line-target-price",
  "cart-fixed",
  "cart-percentage",
  "quantity-tier",
  "spend-tier",
  "nth-item",
  "gift-line",
  "bundle-price",
  "shipping",
  "deferred-credit",
  "loyalty-points",
  "referral",
];

export type PreviewTierBenefit = {
  kind: "percentage" | "fixed" | "gift-pack";
  percentageBps: number | null;
  amountMinor: number | null;
  giftOfferId: string | null;
  giftQty: number | null;
};

export type PreviewTierMode = "all-units" | "marginal";

/**
 * یک پله با کران صریح و چند پاداش.
 * قواعد یکتا: اگر `benefits` پر باشد همان منبع حقیقت است؛ دو مقدار تکی
 * `percentageBps`/`fixedAmountMinor` فقط شکرِ سازگاری برای seedها هستند و
 * هنگام ارزیابی به یک benefit گسترده می‌شوند. کران بالا با `includeMax` صریح است
 * (پیش‌فرض `[from, to)`).
 */
export type PreviewTierRow = {
  id: string;
  minQuantity: number | null;
  maxQuantity: number | null;
  minSubtotalMinor: number | null;
  maxSubtotalMinor: number | null;
  includeMax: boolean;
  benefits?: PreviewTierBenefit[];
  percentageBps: number | null;
  fixedAmountMinor: number | null;
};

/** پاداش‌های مؤثر یک پله؛ `benefits` بر دو مقدار تکی مقدم است. */
export function previewTierBenefits(tier: PreviewTierRow): PreviewTierBenefit[] {
  if (tier.benefits && tier.benefits.length > 0) return tier.benefits;
  if (tier.percentageBps !== null) {
    return [{ kind: "percentage", percentageBps: tier.percentageBps, amountMinor: null, giftOfferId: null, giftQty: null }];
  }
  if (tier.fixedAmountMinor !== null) {
    return [{ kind: "fixed", percentageBps: null, amountMinor: tier.fixedAmountMinor, giftOfferId: null, giftQty: null }];
  }
  return [];
}

/** آیا مقدار در بازهٔ پله می‌افتد؛ کران‌ها صریح و NaN-safe هستند. */
export function previewTierContains(tier: PreviewTierRow, basis: "quantity" | "subtotal", value: number): boolean {
  const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
  const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
  if (from === null) return false;
  if (value < from) return false;
  if (to === null) return true;
  return tier.includeMax ? value <= to : value < to;
}

/** دو پلهٔ هم‌مبنا نباید هم‌پوشانی داشته باشند؛ مقایسهٔ کران‌ها دقیق و بدون اپسیلون است. */
export function previewTierOverlaps(a: PreviewTierRow, b: PreviewTierRow, basis: "quantity" | "subtotal"): boolean {
  const aFrom = basis === "quantity" ? a.minQuantity : a.minSubtotalMinor;
  const bFrom = basis === "quantity" ? b.minQuantity : b.minSubtotalMinor;
  const aTo = basis === "quantity" ? a.maxQuantity : a.maxSubtotalMinor;
  const bTo = basis === "quantity" ? b.maxQuantity : b.maxSubtotalMinor;
  if (aFrom === null || bFrom === null) return false;

  // آیا پلهٔ a کاملاً زیر شروع b تمام می‌شود؟
  const aEndsBelowB = aTo !== null && (a.includeMax ? aTo < bFrom : aTo <= bFrom);
  const bEndsBelowA = bTo !== null && (b.includeMax ? bTo < aFrom : bTo <= aFrom);
  return !aEndsBelowB && !bEndsBelowA;
}

type PreviewRewardBase = { id: string; funding: PreviewFundingSplit };

export type PreviewReward =
  | (PreviewRewardBase & { kind: "line-percentage"; percentageBps: number; capMinor: number | null; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "line-fixed"; amountMinor: number; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "line-target-price"; priceMinor: number; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "cart-fixed"; amountMinor: number; minSubtotalMinor: number | null })
  | (PreviewRewardBase & { kind: "cart-percentage"; percentageBps: number; capMinor: number | null; minSubtotalMinor: number | null })
  | (PreviewRewardBase & { kind: "quantity-tier"; tiers: PreviewTierRow[]; target: PreviewLineSelector; mode?: PreviewTierMode })
  | (PreviewRewardBase & { kind: "spend-tier"; tiers: PreviewTierRow[]; mode?: PreviewTierMode })
  | (PreviewRewardBase & { kind: "nth-item"; n: number; selector: "cheapest" | "most-expensive"; percentageBps: number; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "gift-line"; triggerQty: number; giftVariantId: string; giftQty: number; giftUnitPriceMinor: number; inventoryPolicy: "reserve" | "skip-if-unavailable"; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "bundle-price"; bundleOfferIds: string[]; priceMinor: number; completeness: "all-of" | "choose-n"; chooseCount: number | null })
  | (PreviewRewardBase & { kind: "shipping"; mode: "free" | "percentage" | "fixed"; percentageBps: number | null; amountMinor: number | null; targetMethods: string[] })
  | (PreviewRewardBase & { kind: "deferred-credit"; mode: "amount" | "percentage"; amountMinor: number | null; percentageBps: number | null; destination: "wallet" | "gift-card" })
  | (PreviewRewardBase & { kind: "loyalty-points"; mode: "multiplier" | "fixed"; multiplier: number; fixedPoints: number })
  | (PreviewRewardBase & { kind: "referral"; referrerAmountMinor: number; refereeAmountMinor: number });

export const PREVIEW_FULL_PLATFORM_FUNDING: PreviewFundingSplit = { platformBps: 10000, sellerBps: 0, partnerBps: 0 };
export const PREVIEW_FULL_SELLER_FUNDING: PreviewFundingSplit = { platformBps: 0, sellerBps: 10000, partnerBps: 0 };
export const PREVIEW_SHARED_FUNDING: PreviewFundingSplit = { platformBps: 6000, sellerBps: 4000, partnerBps: 0 };

/**
 * نُه سودِ مالک (P0). تنوع هدف، موتور دوم نیست: تخفیف درصدی روی کالا و سبد
 * یک خانواده‌اند و فقط انتخاب‌گرشان تفاوت دارد. `referral` سود نیست و در P1 حذف می‌شود.
 */
export const PREVIEW_BENEFIT_FAMILIES = [
  "percentage",
  "fixed-amount",
  "set-price",
  "gift-product",
  "gift-bundle",
  "gift-choice",
  "shipping",
  "cashback",
  "loyalty-points",
] as const;

export type PreviewBenefitFamily = (typeof PREVIEW_BENEFIT_FAMILIES)[number];

/** نگاشت هر نوع پاداش به خانوادهٔ سود؛ `null` یعنی این نوع سود نیست. */
export function previewBenefitFamily(kind: PreviewRewardKind): PreviewBenefitFamily | null {
  switch (kind) {
    case "line-percentage":
    case "cart-percentage":
      return "percentage";
    case "line-fixed":
    case "cart-fixed":
      return "fixed-amount";
    case "line-target-price":
      return "set-price";
    case "gift-line":
      return "gift-product";
    case "bundle-price":
      return "gift-bundle";
    case "shipping":
      return "shipping";
    case "deferred-credit":
      return "cashback";
    case "loyalty-points":
      return "loyalty-points";
    // پله‌ها و nth-item شکلِ پاداش‌اند، نه سود تازه؛ سودشان از خانوادهٔ تخفیف می‌آید.
    case "quantity-tier":
    case "spend-tier":
    case "nth-item":
      return "percentage";
    case "referral":
      return null;
  }
}

export function previewNewTierRow(id: string, minQuantity: number | null, minSubtotalMinor: number | null): PreviewTierRow {
  return {
    id,
    minQuantity,
    maxQuantity: null,
    minSubtotalMinor,
    maxSubtotalMinor: null,
    includeMax: false,
    percentageBps: 500,
    fixedAmountMinor: null,
  };
}

/** Reward تازه با مقادیر نمونهٔ صریح؛ هیچ مقدار کسب‌وکار استنتاج نمی‌شود. */
export function previewNewReward(kind: PreviewRewardKind, id: string): PreviewReward {
  const funding = { ...PREVIEW_FULL_PLATFORM_FUNDING };
  const target: PreviewLineSelector = { kind: "all" };
  switch (kind) {
    case "line-fixed":
      return { kind, id, funding, amountMinor: 100000, target };
    case "line-target-price":
      return { kind, id, funding, priceMinor: 1000000, target };
    case "cart-fixed":
      return { kind, id, funding, amountMinor: 200000, minSubtotalMinor: null };
    case "cart-percentage":
      return { kind, id, funding, percentageBps: 1000, capMinor: null, minSubtotalMinor: null };
    case "quantity-tier":
      return { kind, id, funding, target, tiers: [previewNewTierRow(`${id}-t1`, 3, null), previewNewTierRow(`${id}-t2`, 6, null)] };
    case "spend-tier":
      return { kind, id, funding, tiers: [previewNewTierRow(`${id}-t1`, null, 5000000), previewNewTierRow(`${id}-t2`, null, 10000000)] };
    case "nth-item":
      return { kind, id, funding, n: 2, selector: "cheapest", percentageBps: 10000, target };
    case "gift-line":
      return { kind, id, funding, triggerQty: 3, giftVariantId: "variant-gift-sample", giftQty: 1, giftUnitPriceMinor: 350000, inventoryPolicy: "reserve", target };
    case "bundle-price":
      return { kind, id, funding, bundleOfferIds: [], priceMinor: 2000000, completeness: "all-of", chooseCount: null };
    case "shipping":
      return { kind, id, funding, mode: "free", percentageBps: null, amountMinor: null, targetMethods: [] };
    case "deferred-credit":
      return { kind, id, funding, mode: "amount", amountMinor: 100000, percentageBps: null, destination: "wallet" };
    case "loyalty-points":
      return { kind, id, funding, mode: "multiplier", multiplier: 2, fixedPoints: 0 };
    case "referral":
      return { kind, id, funding, referrerAmountMinor: 100000, refereeAmountMinor: 150000 };
    default:
      return { kind: "line-percentage", id, funding, percentageBps: 1000, capMinor: null, target };
  }
}

export function previewRewardAffectsPayable(kind: PreviewRewardKind): boolean {
  return kind !== "gift-line" && kind !== "deferred-credit" && kind !== "loyalty-points" && kind !== "referral";
}

export function previewTierForQuantity(tiers: readonly PreviewTierRow[], quantity: number): PreviewTierRow | null {
  const matches = tiers
    .filter((tier) => previewTierContains(tier, "quantity", quantity))
    .sort((a, b) => (b.minQuantity ?? 0) - (a.minQuantity ?? 0));
  return matches[0] ?? null;
}

/** مجموع پاداش‌های پولی یک پله (هدیه جدا شمرده می‌شود و پول نیست). */
export function previewTierMoneyMinor(tier: PreviewTierRow, basisMinor: number): number {
  return previewTierBenefits(tier).reduce((sum, benefit) => {
    if (benefit.kind === "percentage") return sum + (benefit.percentageBps === null ? 0 : previewApplyRate(basisMinor, benefit.percentageBps));
    if (benefit.kind === "fixed") return sum + Math.min(benefit.amountMinor ?? 0, basisMinor);
    return sum;
  }, 0);
}

/** حالت تجمعی: فقط بخش هر پله، نه کل مبنا؛ مبنا باید پیوسته باشد. */
export function previewMarginalMoneyMinor(tiers: readonly PreviewTierRow[], basis: "quantity" | "subtotal", value: number, unitMinor: number): number {
  let total = 0;
  for (const tier of [...tiers].sort((a, b) => (a.minQuantity ?? a.minSubtotalMinor ?? 0) - (b.minQuantity ?? b.minSubtotalMinor ?? 0))) {
    const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
    const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
    if (from === null || value <= from) continue;
    const upper = to === null ? value : Math.min(value, tier.includeMax ? to : to - (basis === "quantity" ? 1 : 1));
    const span = Math.max(0, upper - from);
    if (span <= 0) continue;
    const spanMinor = basis === "quantity" ? span * unitMinor : span;
    for (const benefit of previewTierBenefits(tier)) {
      if (benefit.kind === "percentage" && benefit.percentageBps !== null) total += previewApplyRate(spanMinor, benefit.percentageBps);
      else if (benefit.kind === "fixed") total += Math.min(benefit.amountMinor ?? 0, spanMinor);
    }
  }
  return total;
}

export function previewTierForSpend(tiers: readonly PreviewTierRow[], subtotalMinor: number): PreviewTierRow | null {
  const matches = tiers
    .filter((tier) => previewTierContains(tier, "subtotal", subtotalMinor))
    .sort((a, b) => (b.minSubtotalMinor ?? 0) - (a.minSubtotalMinor ?? 0));
  return matches[0] ?? null;
}

export type PreviewLineAllocation = { lineId: string; amountMinor: number };

export type PreviewRewardOutcome = {
  rewardId: string;
  kind: PreviewRewardKind;
  benefitMinor: number;
  /** فقط benefitهایی که به مبلغ قابل‌پرداخت اثر می‌گذارند در سبد اعمال می‌شوند. */
  affectsPayable: boolean;
  lineAllocations: PreviewLineAllocation[];
  funding: PreviewFundedAmounts;
  points: number | null;
  evidence: string[];
};

export type PreviewRewardContext = {
  lines: readonly PreviewCartLine[];
  cartSubtotalMinor: number;
  shippingCostMinor: number;
  facts: PreviewFacts;
};

function previewScaleAllocations(allocations: PreviewLineAllocation[], targetMinor: number): PreviewLineAllocation[] {
  const total = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
  if (total === targetMinor) return allocations;
  const parts = previewAllocate(targetMinor, allocations.map((item) => item.amountMinor));
  return allocations.map((item, index) => ({ lineId: item.lineId, amountMinor: parts[index] ?? 0 }));
}

function previewAllocateOverLines(amountMinor: number, lines: readonly PreviewCartLine[]): PreviewLineAllocation[] {
  const parts = previewAllocate(amountMinor, lines.map((line) => previewLineTotal(line)));
  return lines.map((line, index) => ({ lineId: line.id, amountMinor: parts[index] ?? 0 }));
}

/**
 * محاسبهٔ ناب یک reward روی سبد نمونه. این موتور «شبیه‌سازی» است، نه موتور تولیدی:
 * هیچ side effect، هیچ ذخیره و هیچ فراخوانی قیمت‌گذاری/انبار ندارد.
 */
export function previewComputeReward(reward: PreviewReward, context: PreviewRewardContext): PreviewRewardOutcome {
  const evidence: string[] = [];
  const base = {
    rewardId: reward.id,
    kind: reward.kind,
    affectsPayable: previewRewardAffectsPayable(reward.kind),
    points: null as number | null,
  };
  let benefitMinor = 0;
  let allocations: PreviewLineAllocation[] = [];

  switch (reward.kind) {
    case "line-percentage": {
      const lines = previewSelectLines(reward.target, context.lines);
      allocations = lines.map((line) => ({ lineId: line.id, amountMinor: previewApplyRate(previewLineTotal(line), reward.percentageBps) }));
      benefitMinor = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      if (reward.capMinor !== null && benefitMinor > reward.capMinor) {
        benefitMinor = reward.capMinor;
        allocations = previewScaleAllocations(allocations, benefitMinor);
        evidence.push("cap-applied");
      }
      if (lines.length === 0) evidence.push("no-target-lines");
      break;
    }
    case "line-fixed": {
      const lines = previewSelectLines(reward.target, context.lines);
      allocations = lines.map((line) => ({ lineId: line.id, amountMinor: Math.min(reward.amountMinor, previewLineTotal(line)) }));
      benefitMinor = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      if (lines.length === 0) evidence.push("no-target-lines");
      break;
    }
    case "line-target-price": {
      const lines = previewSelectLines(reward.target, context.lines);
      allocations = lines.map((line) => ({
        lineId: line.id,
        amountMinor: Math.min(previewLineTotal(line), Math.max(0, line.unitPriceMinor - reward.priceMinor) * line.quantity),
      }));
      benefitMinor = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      if (benefitMinor === 0) evidence.push("target-price-not-lower");
      break;
    }
    case "cart-fixed": {
      if (reward.minSubtotalMinor !== null && context.cartSubtotalMinor < reward.minSubtotalMinor) {
        evidence.push("min-subtotal-not-met");
        break;
      }
      benefitMinor = Math.min(reward.amountMinor, context.cartSubtotalMinor);
      allocations = previewAllocateOverLines(benefitMinor, context.lines);
      evidence.push("min-subtotal-met");
      break;
    }
    case "cart-percentage": {
      if (reward.minSubtotalMinor !== null && context.cartSubtotalMinor < reward.minSubtotalMinor) {
        evidence.push("min-subtotal-not-met");
        break;
      }
      benefitMinor = previewApplyRate(context.cartSubtotalMinor, reward.percentageBps);
      if (reward.capMinor !== null && benefitMinor > reward.capMinor) {
        benefitMinor = reward.capMinor;
        evidence.push("cap-applied");
      }
      allocations = previewAllocateOverLines(benefitMinor, context.lines);
      break;
    }
    case "quantity-tier": {
      const lines = previewSelectLines(reward.target, context.lines);
      const quantity = lines.reduce((sum, line) => sum + line.quantity, 0);
      const tier = previewTierForQuantity(reward.tiers, quantity);
      if (!tier) {
        evidence.push("no-tier");
        break;
      }
      const subtotal = lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
      benefitMinor = reward.mode === "marginal"
        ? previewMarginalMoneyMinor(reward.tiers, "quantity", quantity, lines.length > 0 ? Math.round(subtotal / Math.max(1, quantity)) : 0)
        : previewTierMoneyMinor(tier, subtotal);
      allocations = previewAllocateOverLines(benefitMinor, lines);
      evidence.push(`tier:${tier.id}`);
      if (reward.mode === "marginal") evidence.push("tier-mode:marginal");
      break;
    }
    case "spend-tier": {
      const tier = previewTierForSpend(reward.tiers, context.cartSubtotalMinor);
      if (!tier) {
        evidence.push("no-tier");
        break;
      }
      benefitMinor = reward.mode === "marginal"
        ? previewMarginalMoneyMinor(reward.tiers, "subtotal", context.cartSubtotalMinor, 0)
        : previewTierMoneyMinor(tier, context.cartSubtotalMinor);
      allocations = previewAllocateOverLines(benefitMinor, context.lines);
      evidence.push(`tier:${tier.id}`);
      if (reward.mode === "marginal") evidence.push("tier-mode:marginal");
      break;
    }
    case "nth-item": {
      const lines = previewSelectLines(reward.target, context.lines);
      const sorted = [...lines].sort((a, b) =>
        reward.selector === "cheapest" ? a.unitPriceMinor - b.unitPriceMinor : b.unitPriceMinor - a.unitPriceMinor,
      );
      const index = Math.max(0, reward.n - 1);
      const line = sorted[index];
      if (!line) {
        evidence.push("not-enough-items");
        break;
      }
      benefitMinor = previewApplyRate(line.unitPriceMinor, reward.percentageBps);
      allocations = [{ lineId: line.id, amountMinor: benefitMinor }];
      evidence.push(`nth-line:${line.id}`);
      break;
    }
    case "gift-line": {
      const lines = previewSelectLines(reward.target, context.lines);
      const quantity = lines.reduce((sum, line) => sum + line.quantity, 0);
      if (quantity < reward.triggerQty) {
        evidence.push("trigger-quantity-not-met");
        break;
      }
      benefitMinor = reward.giftUnitPriceMinor * reward.giftQty;
      evidence.push("gift-line", `inventory:${reward.inventoryPolicy}`);
      break;
    }
    case "bundle-price": {
      const wanted = reward.bundleOfferIds.filter(Boolean);
      const matched = context.lines.filter((line) => wanted.includes(line.offerId));
      const distinct = new Set(matched.map((line) => line.offerId));
      const complete =
        reward.completeness === "all-of"
          ? wanted.length > 0 && wanted.every((id) => distinct.has(id))
          : wanted.length > 0 && (reward.chooseCount ?? 0) > 0 && distinct.size >= (reward.chooseCount ?? 0);
      if (!complete) {
        evidence.push("bundle-incomplete");
        break;
      }
      const subtotal = matched.reduce((sum, line) => sum + previewLineTotal(line), 0);
      benefitMinor = Math.max(0, subtotal - reward.priceMinor);
      allocations = previewAllocateOverLines(benefitMinor, matched);
      if (benefitMinor === 0) evidence.push("bundle-not-cheaper");
      else evidence.push("bundle-complete");
      break;
    }
    case "shipping": {
      const methods = reward.targetMethods.filter(Boolean);
      if (methods.length > 0 && !methods.includes(context.facts.shippingMethod)) {
        evidence.push("shipping-method-not-targeted");
        break;
      }
      if (reward.mode === "free") benefitMinor = context.shippingCostMinor;
      else if (reward.mode === "percentage") benefitMinor = previewApplyRate(context.shippingCostMinor, reward.percentageBps ?? 0);
      else benefitMinor = Math.min(reward.amountMinor ?? 0, context.shippingCostMinor);
      evidence.push(`shipping:${reward.mode}`);
      break;
    }
    case "deferred-credit": {
      benefitMinor =
        reward.mode === "amount"
          ? Math.max(0, reward.amountMinor ?? 0)
          : previewApplyRate(context.cartSubtotalMinor, reward.percentageBps ?? 0);
      evidence.push(`deferred:${reward.destination}`, "post-order");
      break;
    }
    case "loyalty-points": {
      if (reward.mode === "multiplier") {
        base.points = Math.round((context.cartSubtotalMinor / 10000) * reward.multiplier);
      } else {
        base.points = reward.fixedPoints;
      }
      evidence.push(`points:${reward.mode}`);
      break;
    }
    case "referral": {
      benefitMinor = reward.referrerAmountMinor + reward.refereeAmountMinor;
      evidence.push("referral:two-recipients", "post-order");
      break;
    }
  }

  if (benefitMinor < 0) benefitMinor = 0;
  if (benefitMinor === 0) evidence.push("zero-benefit");

  return {
    ...base,
    benefitMinor,
    lineAllocations: allocations.filter((item) => item.amountMinor > 0),
    funding: previewSplitFunding(benefitMinor, reward.funding),
    evidence,
  };
}

/* ————————————————————— کمپین، سقف‌ها و stacking ————————————————————— */

export type PreviewCampaignStatus = "draft" | "scheduled" | "active" | "paused" | "expired";
export type PreviewStackingPolicy = "stackable" | "exclusive" | "best-of" | "group-exclusive" | "priority";

/** ترتیب نمایش وضعیت‌ها در فیلتر فهرست؛ هویت پایدار، برچسب از i18n. */
export const PREVIEW_CAMPAIGN_STATUSES: readonly PreviewCampaignStatus[] = [
  "active",
  "scheduled",
  "draft",
  "paused",
  "expired",
];

export const PREVIEW_STACKING_POLICIES: readonly PreviewStackingPolicy[] = [
  "stackable",
  "exclusive",
  "best-of",
  "group-exclusive",
  "priority",
];

export type PreviewLimits = {
  totalRedemptionsCap: number | null;
  usedTotal: number;
  perCustomerCap: number | null;
  usedByCustomer: number;
  budgetMinor: number | null;
  consumedMinor: number;
  minPriceFloorMinor: number | null;
};

export type PreviewClaimPolicy = "auto" | "code";

/** دامنهٔ کمپین: مالک فروشنده، محافظت و استثناهای سبد. */
export type PreviewCampaignScope = {
  sellerScoped: boolean;
  sellerIds: string[];
  protectedFromOtherDiscounts: boolean;
  excludedOfferIds: string[];
};

export function previewEmptyScope(): PreviewCampaignScope {
  return { sellerScoped: false, sellerIds: [], protectedFromOtherDiscounts: false, excludedOfferIds: [] };
}

export type PreviewCampaign = {
  id: string;
  version: number;
  names: PreviewLocalizedText;
  patternId: string;
  status: PreviewCampaignStatus;
  validFrom: string;
  validTo: string;
  condition: PreviewConditionNode;
  rewards: PreviewReward[];
  stacking: PreviewStackingPolicy;
  priority: number;
  exclusiveGroup: string | null;
  limits: PreviewLimits;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
  /** اختیاری در پیش‌نمایش؛ نبودش یعنی دامنهٔ پیش‌فرض (همهٔ فروشندگان، بدون استثنا). */
  scope?: PreviewCampaignScope;
};

export function previewCloneFunding(split: PreviewFundingSplit): PreviewFundingSplit {
  return { platformBps: split.platformBps, sellerBps: split.sellerBps, partnerBps: split.partnerBps };
}

export function previewCloneTier(tier: PreviewTierRow, id = tier.id): PreviewTierRow {
  return { id, minQuantity: tier.minQuantity, minSubtotalMinor: tier.minSubtotalMinor, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: tier.percentageBps, fixedAmountMinor: tier.fixedAmountMinor };
}

export function previewCloneReward(reward: PreviewReward): PreviewReward {
  const funding = previewCloneFunding(reward.funding);
  switch (reward.kind) {
    case "line-percentage":
      return { ...reward, funding, target: { ...reward.target } };
    case "line-fixed":
      return { ...reward, funding, target: { ...reward.target } };
    case "line-target-price":
      return { ...reward, funding, target: { ...reward.target } };
    case "cart-fixed":
      return { ...reward, funding };
    case "cart-percentage":
      return { ...reward, funding };
    case "quantity-tier":
      return { ...reward, funding, target: { ...reward.target }, tiers: reward.tiers.map((tier) => previewCloneTier(tier)) };
    case "spend-tier":
      return { ...reward, funding, tiers: reward.tiers.map((tier) => previewCloneTier(tier)) };
    case "nth-item":
      return { ...reward, funding, target: { ...reward.target } };
    case "gift-line":
      return { ...reward, funding, target: { ...reward.target } };
    case "bundle-price":
      return { ...reward, funding, bundleOfferIds: [...reward.bundleOfferIds] };
    case "shipping":
      return { ...reward, funding, targetMethods: [...reward.targetMethods] };
    case "deferred-credit":
      return { ...reward, funding };
    case "loyalty-points":
      return { ...reward, funding };
    case "referral":
      return { ...reward, funding };
  }
}

export function previewCloneCondition(node: PreviewConditionNode): PreviewConditionNode {
  if (node.kind === "predicate") {
    const value: PreviewPredicateValue =
      node.value.kind === "set"
        ? { kind: "set", values: [...node.value.values] }
        : node.value.kind === "number"
          ? { kind: "number", from: node.value.from, to: node.value.to }
          : node.value.kind === "boolean"
            ? { kind: "boolean", value: node.value.value }
            : { kind: "enum", value: node.value.value };
    return { ...node, value };
  }
  return { ...node, children: node.children.map((child) => previewCloneCondition(child)) };
}

export function previewCloneCampaign(campaign: PreviewCampaign): PreviewCampaign {
  return {
    ...campaign,
    names: { ...campaign.names },
    condition: previewCloneCondition(campaign.condition),
    rewards: campaign.rewards.map((reward) => previewCloneReward(reward)),
    limits: { ...campaign.limits },
  };
}

export type PreviewLimitState = {
  budgetRemainingMinor: number | null;
  totalRemaining: number | null;
  customerRemaining: number | null;
  budgetRatio: number | null;
};

export function previewLimitState(limits: PreviewLimits): PreviewLimitState {
  return {
    budgetRemainingMinor: limits.budgetMinor === null ? null : Math.max(0, limits.budgetMinor - limits.consumedMinor),
    totalRemaining: limits.totalRedemptionsCap === null ? null : Math.max(0, limits.totalRedemptionsCap - limits.usedTotal),
    customerRemaining: limits.perCustomerCap === null ? null : Math.max(0, limits.perCustomerCap - limits.usedByCustomer),
    budgetRatio: limits.budgetMinor === null || limits.budgetMinor <= 0 ? null : Math.min(1, limits.consumedMinor / limits.budgetMinor),
  };
}

export type PreviewRejectionReason =
  | "not-active"
  | "outside-validity"
  | "condition-not-met"
  | "no-benefit"
  | "budget-exhausted"
  | "total-limit"
  | "customer-limit"
  | "exclusive-lost"
  | "best-of-lost"
  | "conflict-fail-closed"
  | "min-price-floor";

export type PreviewRejection = { campaignId: string; reason: PreviewRejectionReason; detail: string | null };

/** فهرست پایدار دلایل رد برای فیلتر/شمارش در UI؛ برچسب از i18n. */
export const PREVIEW_REJECTION_REASONS: readonly PreviewRejectionReason[] = [
  "not-active",
  "outside-validity",
  "condition-not-met",
  "no-benefit",
  "budget-exhausted",
  "total-limit",
  "customer-limit",
  "exclusive-lost",
  "best-of-lost",
  "conflict-fail-closed",
  "min-price-floor",
];

export type PreviewFiredReward = {
  campaignId: string;
  campaignVersion: number;
  rewardId: string;
  kind: PreviewRewardKind;
  benefitMinor: number;
  payableBenefitMinor: number;
  allocations: PreviewLineAllocation[];
  funding: PreviewFundedAmounts;
  points: number | null;
  evidence: string[];
};

export type PreviewSimulationInput = {
  campaigns: readonly PreviewCampaign[];
  cart: PreviewCartFixture;
  couponCode: string | null;
  nowIso?: string;
};

export type PreviewSimulationResult = {
  cartId: string;
  currency: string;
  lineResults: Array<{ lineId: string; subtotalMinor: number; discountMinor: number; payableMinor: number }>;
  order: {
    subtotalMinor: number;
    lineDiscountMinor: number;
    shippingBaseMinor: number;
    shippingDiscountMinor: number;
    payableMinor: number;
  };
  funding: PreviewFundedAmounts & { benefitMinor: number };
  fired: PreviewFiredReward[];
  rejected: PreviewRejection[];
  evidence: Array<{ campaignId: string; nodeId: string; field: PreviewFactField; matched: boolean }>;
  budgetRemainingMinor: number | null;
};

type PreviewCandidate = {
  campaign: PreviewCampaign;
  outcome: PreviewRewardOutcome;
};

function previewInValidity(campaign: PreviewCampaign, nowIso: string): boolean {
  const now = Date.parse(nowIso);
  const from = Date.parse(campaign.validFrom);
  const to = Date.parse(campaign.validTo);
  if (!Number.isFinite(now) || !Number.isFinite(from) || !Number.isFinite(to)) return false;
  return now >= from && now <= to;
}

function previewCampaignBenefit(campaign: PreviewCampaign, context: PreviewRewardContext): { outcomes: PreviewRewardOutcome[]; benefitMinor: number } {
  const outcomes = campaign.rewards.map((reward) => previewComputeReward(reward, context));
  return { outcomes, benefitMinor: outcomes.reduce((sum, outcome) => sum + outcome.benefitMinor, 0) };
}

/**
 * شبیه‌سازی قطعی یک سبد در برابر کمپین‌های نمونه.
 *
 * ترتیب حل تعارض عیناً از kernel: (۱) رد نامناسب‌ها؛ (۲) تفکیک گروه انحصاری؛
 * (۳) BestOf داخل گروه؛ (۴) ترتیب priority desc و سپس id asc؛ (۵) اعمال با سقف/budget/floor.
 * هر تساوی حل‌نشده «fail closed» و بدون تخفیف ثبت می‌شود.
 */
export function previewSimulate({ campaigns, cart, couponCode, nowIso = PREVIEW_NOW_ISO }: PreviewSimulationInput): PreviewSimulationResult {
  const facts = previewCartFacts(cart, couponCode);
  const context: PreviewRewardContext = {
    lines: cart.lines,
    cartSubtotalMinor: facts.cartSubtotalMinor,
    shippingCostMinor: cart.shippingCostMinor,
    facts,
  };
  const rejected: PreviewRejection[] = [];
  const evidence: PreviewSimulationResult["evidence"] = [];
  const candidates: PreviewCandidate[] = [];

  for (const campaign of campaigns) {
    if (campaign.status !== "active") {
      rejected.push({ campaignId: campaign.id, reason: "not-active", detail: campaign.status });
      continue;
    }
    if (!previewInValidity(campaign, nowIso)) {
      rejected.push({ campaignId: campaign.id, reason: "outside-validity", detail: null });
      continue;
    }
    if (campaign.limits.totalRedemptionsCap !== null && campaign.limits.usedTotal >= campaign.limits.totalRedemptionsCap) {
      rejected.push({ campaignId: campaign.id, reason: "total-limit", detail: null });
      continue;
    }
    if (campaign.limits.perCustomerCap !== null && campaign.limits.usedByCustomer >= campaign.limits.perCustomerCap) {
      rejected.push({ campaignId: campaign.id, reason: "customer-limit", detail: null });
      continue;
    }
    if (campaign.limits.budgetMinor !== null && campaign.limits.consumedMinor >= campaign.limits.budgetMinor) {
      rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: null });
      continue;
    }
    const evaluation = previewEvaluateTree(campaign.condition, facts);
    for (const item of evaluation.evidence) {
      evidence.push({ campaignId: campaign.id, nodeId: item.nodeId, field: item.field, matched: item.matched });
    }
    if (!evaluation.matched) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: null });
      continue;
    }
    const { outcomes, benefitMinor } = previewCampaignBenefit(campaign, context);
    if (benefitMinor <= 0) {
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: null });
      continue;
    }
    const primary = outcomes.filter((outcome) => outcome.benefitMinor > 0).sort((a, b) => b.benefitMinor - a.benefitMinor)[0]!;
    candidates.push({ campaign: campaign, outcome: primary });
  }

  const benefitOf = (candidate: PreviewCandidate): number =>
    candidate.campaign.rewards.reduce((sum, reward) => sum + previewComputeReward(reward, context).benefitMinor, 0);

  const winners: PreviewCandidate[] = [];
  const exclusive = candidates.filter((candidate) => candidate.campaign.stacking === "exclusive");
  if (exclusive.length > 0) {
    const sorted = [...exclusive].sort(
      (a, b) => b.campaign.priority - a.campaign.priority || a.campaign.id.localeCompare(b.campaign.id),
    );
    winners.push(sorted[0]!);
    for (const candidate of candidates) {
      if (candidate === sorted[0]) continue;
      rejected.push({ campaignId: candidate.campaign.id, reason: "exclusive-lost", detail: sorted[0]!.campaign.id });
    }
  } else {
    const groupExclusive = candidates.filter((candidate) => candidate.campaign.stacking === "group-exclusive");
    const groupWinners = new Set<string>();
    const groups = new Map<string, PreviewCandidate[]>();
    for (const candidate of groupExclusive) {
      const key = candidate.campaign.exclusiveGroup ?? candidate.campaign.id;
      groups.set(key, [...(groups.get(key) ?? []), candidate]);
    }
    for (const [groupKey, members] of groups) {
      const scored = members.map((member) => ({ member, benefit: benefitOf(member) }));
      const top = Math.max(...scored.map((item) => item.benefit));
      const tied = scored.filter((item) => item.benefit === top);
      if (tied.length > 1) {
        for (const item of members) {
          rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: groupKey });
        }
        continue;
      }
      const winner = tied[0]!.member;
      winners.push(winner);
      groupWinners.add(winner.campaign.id);
      for (const item of members) {
        if (item.campaign.id !== winner.campaign.id) {
          rejected.push({ campaignId: item.campaign.id, reason: "exclusive-lost", detail: winner.campaign.id });
        }
      }
    }

    const bestOf = candidates.filter((candidate) => candidate.campaign.stacking === "best-of" && !groupWinners.has(candidate.campaign.id));
    if (bestOf.length > 0) {
      const scored = bestOf.map((member) => ({ member, benefit: benefitOf(member) }));
      const top = Math.max(...scored.map((item) => item.benefit));
      const tied = scored.filter((item) => item.benefit === top);
      if (tied.length > 1) {
        for (const item of bestOf) rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: "best-of" });
      } else {
        const winner = tied[0]!.member;
        winners.push(winner);
        for (const item of bestOf) {
          if (item.campaign.id !== winner.campaign.id) {
            rejected.push({ campaignId: item.campaign.id, reason: "best-of-lost", detail: winner.campaign.id });
          }
        }
      }
    }

    for (const candidate of candidates) {
      const handled =
        groupExclusive.some((item) => item.campaign.id === candidate.campaign.id) ||
        bestOf.some((item) => item.campaign.id === candidate.campaign.id);
      if (!handled) winners.push(candidate);
    }
  }

  const ordered = [...winners].sort(
    (a, b) => b.campaign.priority - a.campaign.priority || a.campaign.id.localeCompare(b.campaign.id),
  );

  const lineDiscounts = new Map<string, number>(cart.lines.map((line) => [line.id, 0]));
  const fired: PreviewFiredReward[] = [];
  let fundingTotal = { ...PREVIEW_ZERO_FUNDING };
  let benefitTotal = 0;
  let shippingDiscount = 0;
  const budgetRemaining = new Map<string, number | null>(
    campaigns.map((campaign) => [campaign.id, previewLimitState(campaign.limits).budgetRemainingMinor]),
  );

  for (const candidate of ordered) {
    const campaign = candidate.campaign;
    let remainingBudget = budgetRemaining.get(campaign.id) ?? null;
    for (const reward of campaign.rewards) {
      const outcome = previewComputeReward(reward, context);
      if (outcome.benefitMinor <= 0) continue;
      let benefit = outcome.benefitMinor;
      const notes = [...outcome.evidence];
      if (remainingBudget !== null && remainingBudget <= 0) {
        rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: reward.id });
        break;
      }
      if (remainingBudget !== null && benefit > remainingBudget) {
        benefit = remainingBudget;
        notes.push("budget-partial");
      }

      let allocations = outcome.lineAllocations;
      if (outcome.affectsPayable && allocations.length > 0) {
        const scaled = previewScaleAllocations(allocations, benefit);
        const floor = campaign.limits.minPriceFloorMinor;
        allocations = scaled.map((allocation) => {
          if (floor === null) return allocation;
          const line = cart.lines.find((item) => item.id === allocation.lineId);
          if (!line) return allocation;
          const allowed = Math.max(0, previewLineTotal(line) - floor * line.quantity - (lineDiscounts.get(line.id) ?? 0));
          if (allocation.amountMinor <= allowed) return allocation;
          notes.push("floor-applied");
          return { lineId: allocation.lineId, amountMinor: allowed };
        });
        benefit = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      }

      if (benefit <= 0) {
        rejected.push({ campaignId: campaign.id, reason: benefit === 0 ? "min-price-floor" : "no-benefit", detail: reward.id });
        continue;
      }

      for (const allocation of allocations) {
        lineDiscounts.set(allocation.lineId, (lineDiscounts.get(allocation.lineId) ?? 0) + allocation.amountMinor);
      }
      if (reward.kind === "shipping") shippingDiscount += benefit;
      const funding = previewSplitFunding(benefit, reward.funding);
      fundingTotal = previewAddFunding(fundingTotal, funding);
      benefitTotal += benefit;
      if (remainingBudget !== null) remainingBudget = Math.max(0, remainingBudget - benefit);
      fired.push({
        campaignId: campaign.id,
        campaignVersion: campaign.version,
        rewardId: reward.id,
        kind: reward.kind,
        benefitMinor: benefit,
        payableBenefitMinor: outcome.affectsPayable ? benefit : 0,
        allocations,
        funding,
        points: outcome.points,
        evidence: notes,
      });
    }
    budgetRemaining.set(campaign.id, remainingBudget);
  }

  const lineResults = cart.lines.map((line) => {
    const subtotalMinor = previewLineTotal(line);
    const discountMinor = Math.min(subtotalMinor, lineDiscounts.get(line.id) ?? 0);
    return { lineId: line.id, subtotalMinor, discountMinor, payableMinor: subtotalMinor - discountMinor };
  });
  const subtotal = lineResults.reduce((sum, line) => sum + line.subtotalMinor, 0);
  const lineDiscount = lineResults.reduce((sum, line) => sum + line.discountMinor, 0);
  const payable = subtotal - lineDiscount + cart.shippingCostMinor - Math.min(shippingDiscount, cart.shippingCostMinor);

  const simulatedBudgetRemaining =
    campaigns.length === 1 ? budgetRemaining.get(campaigns[0]!.id) ?? null : null;

  return {
    cartId: cart.id,
    currency: PREVIEW_STORE_CURRENCY,
    lineResults,
    order: {
      subtotalMinor: subtotal,
      lineDiscountMinor: lineDiscount,
      shippingBaseMinor: cart.shippingCostMinor,
      shippingDiscountMinor: Math.min(shippingDiscount, cart.shippingCostMinor),
      payableMinor: payable,
    },
    funding: { ...fundingTotal, benefitMinor: benefitTotal },
    fired,
    rejected,
    evidence,
    budgetRemainingMinor: simulatedBudgetRemaining,
  };
}

/** بررسی ناوردای مالی نتیجهٔ شبیه‌سازی؛ در تست و نشانگر UI استفاده می‌شود. */
export function previewSimulationIsConsistent(result: PreviewSimulationResult): boolean {
  const lineSum = result.lineResults.reduce((sum, line) => sum + line.discountMinor, 0);
  if (lineSum !== result.order.lineDiscountMinor) return false;
  if (result.order.payableMinor < 0) return false;
  const fundingSum = result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor;
  if (fundingSum !== result.funding.benefitMinor) return false;
  const firedBenefit = result.fired.reduce((sum, reward) => sum + reward.benefitMinor, 0);
  if (firedBenefit !== result.funding.benefitMinor) return false;
  return result.lineResults.every((line) => line.discountMinor <= line.subtotalMinor);
}

/** مجموع benefit قابل‌پرداخت برای نمایش «تخفیف سفارش» در سبد. */
export function previewPayableBenefit(result: PreviewSimulationResult): number {
  return result.fired.reduce((sum, reward) => sum + reward.payableBenefitMinor, 0);
}

/* ————————————————————— قالب‌های شروع ————————————————————— */

export type PreviewTemplateConfig = {
  condition: PreviewConditionNode;
  rewards: PreviewReward[];
  stacking: PreviewStackingPolicy;
  priority: number;
  exclusiveGroup: string | null;
  limits: PreviewLimits;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
};

/** ساخت کمپین تازه از یک قالب؛ همهٔ شناسه‌ها پیشوند campaign تازه می‌گیرند. */
export function previewCampaignFromTemplate(
  id: string,
  names: PreviewLocalizedText,
  patternId: string,
  config: PreviewTemplateConfig,
): PreviewCampaign {
  return {
    id,
    version: 1,
    names: { ...names },
    patternId,
    status: "draft",
    validFrom: "2026-11-01T00:00:00Z",
    validTo: "2026-12-31T23:59:59Z",
    condition: previewCloneCondition(config.condition),
    rewards: config.rewards.map((reward) => previewCloneReward(reward)),
    stacking: config.stacking,
    priority: config.priority,
    exclusiveGroup: config.exclusiveGroup,
    limits: { ...config.limits },
    claimPolicy: config.claimPolicy,
    couponCode: config.couponCode,
  };
}

export function previewEmptyLimits(): PreviewLimits {
  return {
    totalRedemptionsCap: null,
    usedTotal: 0,
    perCustomerCap: null,
    usedByCustomer: 0,
    budgetMinor: null,
    consumedMinor: 0,
    minPriceFloorMinor: null,
  };
}
