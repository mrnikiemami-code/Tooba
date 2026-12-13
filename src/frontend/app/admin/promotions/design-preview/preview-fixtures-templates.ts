/**
 * TOOBA-PROMOTION-P0 — پیکربندی شروع ۳۵ الگو و seed کمپین از قالب.
 */
import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_FULL_SELLER_FUNDING,
  PREVIEW_PATTERNS,
  PREVIEW_SHARED_FUNDING,
  previewCampaignFromTemplate,
  previewEmptyLimits,
} from "./preview-model.ts";
import type {
  PreviewCampaign,
  PreviewConditionNode,
  PreviewReward,
  PreviewTemplateConfig,
  PreviewTierRow,
} from "./preview-model.ts";
import {
  allOf,
  enumValue,
  numberValue,
  predicate,
  reward,
  setValue,
} from "./preview-fixtures-helpers.ts";

/** هر ۳۵ الگو یک پیکربندی شروع صریح و هم‌معنا با عنوانش دارد؛ هیچ الگویی بدون reward ساخته نمی‌شود. */
const shared = PREVIEW_SHARED_FUNDING;
const platform = PREVIEW_FULL_PLATFORM_FUNDING;
const seller = PREVIEW_FULL_SELLER_FUNDING;

/** شرط «همهٔ سبدها»: یک leaf همیشه‌درست، تا گروه خالیِ نامعتبر ساخته نشود. */
const anyCart = (): PreviewConditionNode =>
  allOf("g-1", [predicate("p-0", "currency", "eq", enumValue("IRR"))]);

function config(
  condition: PreviewConditionNode,
  rewards: PreviewReward[],
  extra: Partial<PreviewTemplateConfig> = {},
): PreviewTemplateConfig {
  return {
    condition,
    rewards,
    stacking: "stackable",
    priority: 100,
    exclusiveGroup: null,
    limits: previewEmptyLimits(),
    claimPolicy: "auto",
    couponCode: null,
    ...extra,
  };
}

/** ساخت صریح پله؛ هر کران و سود و تکرار قابل کنترل است. */
function tierRow(id: string, row: Partial<PreviewTierRow>): PreviewTierRow {
  return {
    id,
    minQuantity: row.minQuantity ?? null,
    maxQuantity: row.maxQuantity ?? null,
    minSubtotalMinor: row.minSubtotalMinor ?? null,
    maxSubtotalMinor: row.maxSubtotalMinor ?? null,
    includeMax: row.includeMax ?? false,
    includeMin: row.includeMin,
    benefits: row.benefits,
    repeatEvery: row.repeatEvery,
    repeatCap: row.repeatCap,
    percentageBps: row.percentageBps ?? null,
    fixedAmountMinor: row.fixedAmountMinor ?? null,
  };
}

const atOffer = (id: string) => ({ kind: "offer" as const, ids: [id] });
const allTarget = () => ({ kind: "all" as const });

export const PREVIEW_TEMPLATE_CONFIGS: Readonly<Record<string, PreviewTemplateConfig>> = {
  // P01 درصد تخفیف روی یک پیشنهاد
  "P01": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-1"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: atOffer("offer-1"), funding: platform }),
  ]),
  // P02 مبلغ ثابت روی خط
  "P02": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-1"]))]), [
    reward({ id: "r-1", kind: "line-fixed", amountMinor: 100_000, capMinor: null, target: atOffer("offer-1"), funding: platform }),
  ]),
  // P03 قیمت ویژه — explicit per-offer authoring with the offer's own current price snapshot.
  "P03": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-5"]))]), [
    reward({
      id: "r-1", kind: "line-target-price", priceMinor: 250_000, target: atOffer("offer-5"), funding: seller,
      design: {
        targetMode: "selected", specialPriceQtyCap: null,
        offerPrices: [{ offerId: "offer-5", priceMinor: 250_000, currentMinor: 300_000, currency: "IRR", sellerId: "seller-1" }],
      },
    }),
  ]),
  // P04 آستانهٔ تعداد → سود
  "P04": config(anyCart(), [
    reward({ id: "r-1", kind: "quantity-tier", target: allTarget(), tiers: [tierRow("t-1", { minQuantity: 3, percentageBps: 500 })], funding: seller }),
  ]),
  // P05 پلکانی تعدادی (تمام مقدار)
  "P05": config(anyCart(), [
    reward({
      id: "r-1",
      kind: "quantity-tier",
      target: allTarget(),
      mode: "all-units",
      tiers: [
        tierRow("t-1", { minQuantity: 3, maxQuantity: 10, percentageBps: 500 }),
        tierRow("t-2", { minQuantity: 10, percentageBps: 1000 }),
      ],
      funding: seller,
    }),
  ]),
  // P06 پلکانی مبلغی (تمام مقدار)
  "P06": config(anyCart(), [
    reward({
      id: "r-1",
      kind: "spend-tier",
      mode: "all-units",
      tiers: [
        tierRow("t-1", { minSubtotalMinor: 5_000_000, maxSubtotalMinor: 10_000_000, percentageBps: 500 }),
        tierRow("t-2", { minSubtotalMinor: 10_000_000, percentageBps: 800 }),
      ],
      funding: shared,
    }),
  ]),
  // P07 پلکانی تجمعی
  "P07": config(anyCart(), [
    reward({
      id: "r-1",
      kind: "spend-tier",
      mode: "marginal",
      tiers: [
        tierRow("t-1", { minSubtotalMinor: 5_000_000, maxSubtotalMinor: 10_000_000, percentageBps: 800 }),
        tierRow("t-2", { minSubtotalMinor: 10_000_000, percentageBps: 1000 }),
      ],
      funding: shared,
    }),
  ]),
  // P08 هدیهٔ همان پیشنهاد
  "P08": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-3"]))]), [
    reward({
      id: "r-1",
      kind: "gift-line",
      giftMode: "same",
      triggerQty: 3,
      giftVariantId: "variant-1",
      giftQty: 1,
      giftUnitPriceMinor: 2_400_000,
      inventoryPolicy: "reserve",
      target: atOffer("offer-3"),
      funding: seller,
    }),
  ]),
  // P09 هدیهٔ پیشنهاد متفاوت
  "P09": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-3"]))]), [
    reward({
      id: "r-1",
      kind: "gift-line",
      giftMode: "different",
      triggerQty: 1,
      giftVariantId: "variant-3",
      giftQty: 1,
      giftUnitPriceMinor: 3_200_000,
      inventoryPolicy: "reserve",
      target: atOffer("offer-3"),
      funding: seller,
    }),
  ]),
  // P10 پک هدیه
  "P10": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(10_000_000))]), [
    reward({
      id: "r-1",
      kind: "gift-line",
      giftMode: "pack",
      triggerQty: 1,
      giftVariantId: "variant-1",
      giftQty: 1,
      giftUnitPriceMinor: 0,
      inventoryPolicy: "reserve",
      target: allTarget(),
      components: [
        { offerId: "offer-3", quantity: 1, unitPriceMinor: 2_400_000 },
        { offerId: "offer-5", quantity: 1, unitPriceMinor: 300_000 },
      ],
      funding: shared,
    }),
  ]),
  // P11 انتخاب هدیه
  "P11": config(anyCart(), [
    reward({
      id: "r-1",
      kind: "gift-line",
      giftMode: "choice",
      triggerQty: 2,
      giftVariantId: "variant-2",
      giftQty: 1,
      giftUnitPriceMinor: 400_000,
      inventoryPolicy: "reserve",
      target: allTarget(),
      choices: ["offer-2", "offer-4"],
      chooseCount: 1,
      funding: seller,
    }),
  ]),
  // P12 تکرارشونده با سقف
  "P12": config(anyCart(), [
    reward({
      id: "r-1",
      kind: "quantity-tier",
      target: allTarget(),
      repeatEvery: 3,
      repeatCap: 2,
      tiers: [tierRow("t-1", { minQuantity: 3, fixedAmountMinor: 100_000 })],
      funding: seller,
    }),
  ]),
  // P13 خرید ترکیبی (A و B)
  "P13": config(
    allOf("g-1", [
      predicate("p-1", "offerId", "in", setValue(["offer-2"])),
      predicate("p-2", "offerId", "in", setValue(["offer-4"])),
    ]),
    [reward({ id: "r-1", kind: "line-fixed", amountMinor: 200_000, capMinor: null, target: atOffer("offer-4"), funding: seller })],
  ),
  // P14 قیمت ویژهٔ بسته — one catalog-owned fixed bundle.
  "P14": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-2", "offer-4"]))]), [
    reward({
      id: "r-1", kind: "bundle-price", bundleOfferIds: ["offer-2", "offer-4"], priceMinor: 2_600_000,
      completeness: "all-of", chooseCount: null, funding: shared,
      design: { bundleId: "bundle-basket-1", specialPriceQtyCap: null },
    }),
  ]),
  // P15 ارزان‌ترین واحد رایگان
  "P15": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(10_000_000))]), [
    reward({ id: "r-1", kind: "nth-item", n: 1, selector: "cheapest", percentageBps: 10000, target: allTarget(), funding: platform }),
  ]),
  // P16 واحد دوم ۵۰٪
  "P16": config(anyCart(), [
    reward({ id: "r-1", kind: "nth-item", n: 2, selector: "cheapest", percentageBps: 5000, target: allTarget(), funding: platform }),
  ]),
  // P17 خرید اول
  "P17": config(allOf("g-1", [predicate("p-1", "firstPurchase", "isTrue", { kind: "boolean", value: true })]), [
    reward({ id: "r-1", kind: "cart-fixed", amountMinor: 300_000, minSubtotalMinor: null, funding: platform }),
  ]),
  // P18 خرید چندم
  "P18": config(allOf("g-1", [predicate("p-1", "lifetimeOrderCount", "gte", numberValue(5))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1000, capMinor: 1_000_000, minSubtotalMinor: null, funding: platform }),
  ]),
  // P19 عضویت
  "P19": config(allOf("g-1", [predicate("p-1", "membershipTier", "eq", enumValue("gold"))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 800, capMinor: null, target: allTarget(), funding: platform }),
  ]),
  // P20 مشتری غیرفعال — نیازمند fact پنجرهٔ آخرین خرید (History owner)، gated.
  "P20": config(anyCart(), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 500, capMinor: null, minSubtotalMinor: null, funding: platform }),
  ]),
  // P21 سابقهٔ خرید خالص
  "P21": config(allOf("g-1", [predicate("p-1", "lifetimeSpend", "gte", numberValue(50_000_000))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 500, capMinor: null, minSubtotalMinor: null, funding: platform }),
  ]),
  // P22 مشارکتی فروشنده/پلتفرم
  "P22": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-1"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: atOffer("offer-1"), funding: shared }),
  ]),
  // P23 کوپن با سقف‌ها
  "P23": config(allOf("g-1", [predicate("p-1", "couponCode", "in", setValue(["TOOBA15"]))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1500, capMinor: 1_000_000, minSubtotalMinor: null, funding: platform }),
  ], { claimPolicy: "code", couponCode: "TOOBA15", limits: { ...previewEmptyLimits(), perCustomerCap: 3, usedByCustomer: 0 } }),
  // P24 ارسال رایگان بالای آستانه
  "P24": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(5_000_000))]), [
    reward({ id: "r-1", kind: "shipping", mode: "free", percentageBps: null, amountMinor: null, targetMethods: [], funding: platform }),
  ]),
  // P25 تخفیف هزینهٔ ارسال
  "P25": config(anyCart(), [
    reward({ id: "r-1", kind: "shipping", mode: "percentage", percentageBps: 5000, amountMinor: null, targetMethods: ["express"], funding: shared }),
  ]),
  // P26 بازهٔ زمان‌دار
  "P26": config(anyCart(), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1000, capMinor: 2_000_000, minSubtotalMinor: null, funding: platform }),
  ]),
  // P27 فروش لحظه‌ای با سهمیه
  "P27": config(anyCart(), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 2000, capMinor: 1_500_000, target: atOffer("offer-1"), funding: platform }),
  ], { limits: { ...previewEmptyLimits(), totalRedemptionsCap: 300, usedTotal: 0 } }),
  // P28 مقصد تأییدشده
  "P28": config(allOf("g-1", [predicate("p-1", "market", "eq", enumValue("iran"))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 500, capMinor: null, minSubtotalMinor: null, funding: platform }),
  ]),
  // P29 کانال فروش
  "P29": config(allOf("g-1", [predicate("p-1", "salesChannel", "eq", enumValue("app"))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 500, capMinor: null, minSubtotalMinor: null, funding: platform }),
  ]),
  // P30 روش پرداخت — سیاست مالک، gated.
  "P30": config(allOf("g-1", [predicate("p-1", "paymentMethod", "eq", enumValue("wallet"))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 500, capMinor: null, target: allTarget(), funding: platform }),
  ]),
  // P31 مشتری/گروه هدف
  "P31": config(allOf("g-1", [
    predicate("p-1", "organizationPartyId", "in", setValue(["org-1"])),
    predicate("p-2", "customerSegment", "eq", enumValue("b2b")),
  ]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1000, capMinor: 3_000_000, minSubtotalMinor: null, funding: shared }),
  ]),
  // P32 Cashback — تعهد معوق کیف پول، gated.
  "P32": config(anyCart(), [
    reward({ id: "r-1", kind: "deferred-credit", mode: "amount", amountMinor: 200_000, percentageBps: null, destination: "wallet", funding: platform }),
  ]),
  // P33 امتیاز وفاداری — مالکیت P2، gated.
  "P33": config(anyCart(), [
    reward({ id: "r-1", kind: "loyalty-points", mode: "multiplier", multiplier: 2, fixedPoints: 0, funding: platform }),
  ]),
  // P34 معرفی مشتری — مالکیت P2، gated.
  "P34": config(anyCart(), [
    reward({ id: "r-1", kind: "referral", referrerAmountMinor: 100_000, refereeAmountMinor: 150_000, funding: platform }),
  ]),
  // P35 ترکیب پاداش‌ها و سقف‌ها
  "P35": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(10_000_000))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: atOffer("offer-1"), funding: platform }),
    reward({ id: "r-2", kind: "cart-fixed", amountMinor: 100_000, minSubtotalMinor: null, funding: seller }),
  ], { limits: { ...previewEmptyLimits(), budgetMinor: 5_000_000, consumedMinor: 0 } }),
};

/** ساخت کمپین نمونه از یک الگو؛ نام الگو از فهرست پایدار `PREVIEW_PATTERNS` می‌آید. */
export function previewTemplateSeed(patternId: string, campaignId: string): PreviewCampaign | null {
  const pattern = PREVIEW_PATTERNS.find((row) => row.id === patternId);
  const templateConfig = PREVIEW_TEMPLATE_CONFIGS[patternId];
  if (!pattern || !templateConfig) return null;
  return previewCampaignFromTemplate(campaignId, pattern.titles, patternId, templateConfig);
}

/** پیش‌نویس تازه با شرط خالی — شروع سازندهٔ شرط برای آفرِ یک پیشنهاد. */
export function previewEmptyCondition(id: string): PreviewConditionNode {
  return { kind: "group", id, operator: "all", children: [] };
}
