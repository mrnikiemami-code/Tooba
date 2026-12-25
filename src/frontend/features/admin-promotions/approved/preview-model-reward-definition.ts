/** Preview-only reward definition and construction; no evaluator or persistence. */
import type { PreviewCartLine, PreviewLineSelector } from "./preview-model-cart.ts";
import type { PreviewFacts } from "./preview-model-eval.ts";
import type { PreviewFundedAmounts, PreviewFundingSplit } from "./preview-model-money.ts";
import { previewNewTierRow } from "./preview-model-tiers.ts";
import type { PreviewTierMode, PreviewTierRow } from "./preview-model-tiers.ts";
import type { PreviewGiftCandidate, PreviewGiftItem, PreviewGiftProvenance } from "./preview-gift-candidates.ts";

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

/**
 * TOOBA-S11-A final design fields, kept optional so the accepted preview model and its tests
 * stay intact while the approved design (targets, bases, shared bundle, gift choice, funding
 * recipes, repeat matrix) is authored in this preview only.
 */
export type PreviewRewardDesign = {
  targetMode?: "matched" | "cart" | "selected";
  /** Design-only filtered reference intent, never a committed server membership set. */
  targetSelectionPreview?: import("../../../design-system/app-grid-selection/dialog-types.ts").AppGridSelectionSnapshot;
  amountBasis?: "per-unit" | "total";
  /** Canonical common-price selection: server-owned set reference (never embedded IDs). */
  offerSelection?: { selectionSetId: string; setRevision: number; memberCount: number; currency: string; specialPriceMinor: number } | null;
  offerPrices?: Array<{
    offerId: string; targetId?: string; priceMinor: number; currentMinor?: number; currency?: string; label?: string; sellerId?: string;
    productTitle?: string; variantLabel?: string; sellerLabel?: string;
  }>;
  /** Bounded owner-authored special-price table; bundle rows are design-only until the catalog contract is connected. */
  scopedPriceScopeKey?: string;
  /** Explicit persisted matrix mode and immutable server binding, not the locally derived UI scope key. */
  scopedPriceMode?: "items";
  scopedPriceBinding?: string;
  bundlePrices?: import("./preview-scoped-price-model.ts").ScopedBundlePrice[];
  /** Approved gift economic valuation (Funding tab authority only; preview). */
  giftValuationMinor?: number | null;
  /** Versioned per-distinct-gift economic values; absent keeps the scalar legacy value read-only. */
  giftValuationVersion?: 2;
  giftValuations?: Array<{ key: string; amountMinor: number; currency: string; authority?: "marketplace" | "supplier" }>;
  /** Authored in Limits only: max special-priced units (unit mode) or complete bundles (bundle mode). */
  specialPriceQtyCap?: number | null;
  specialPriceQtyPrecision?: number;
  /** Historical count cap on a unit SetPrice; read-only, never a quantity conversion. */
  specialPriceLegacyCountCap?: number | null;
  giftBundleId?: string;
  giftSellerId?: string;
  choiceOptions?: Array<{ id: string; offerId: string; variantId: string; bundleId: string | null; quantity: number; available: boolean }>;
  bundleId?: string;
  persistedBundleRevision?: { bundleId: string; revision: number };
  bundleMode?: "fixed" | "choose-n";
  methodMode?: "all" | "selected";
  /** Versioned next-purchase credit authoring; null expiry means no expiry, measured from release. */
  creditVersion?: 2;
  creditCapMinor?: number | null;
  creditExpiryDays?: number | null;
  /** New authoring: fixed points or points per complete net eligible spend increment. */
  loyaltyVersion?: 2;
  incrementMinor?: number;
  pointsPerIncrement?: number;
  repeatStep?: number | null;
  repeatCap?: number | null;
  repeatEnabled?: boolean;
  /** UAT-03 fixed amount authoring: three direct modes; absence means legacy/once. */
  fixedMode?: "once" | "per-unit" | "combination";
  /** Complete-combination required quantities, one row per distinct eligible product (stable product id). */
  combinationQuantities?: import("./preview-fixed-combination.ts").PreviewCombinationRow[];
  combinationScopeFingerprint?: string;
  /** Explicit version marker for the new inclusive/cumulative tier semantics; absent = legacy tier evaluator. */
  tierVersion?: number;
  /** Validated authoritative max decimal places for tier quantity bounds; absence on tierVersion 2 means whole units. */
  quantityPrecision?: number;
  /** Explicit versioned unified gift collection marker; absent = legacy scalar/pack/choice evaluator preserved. */
  giftVersion?: number;
  /** Unified gift rows (Offer identity or BundleId+revision) for both gift benefits; no price fields. */
  giftItems?: PreviewGiftItem[];
};

type PreviewRewardBase = { id: string; funding: PreviewFundingSplit; design?: PreviewRewardDesign };

/**
 * شکل هدیه، نه موتور دوم: «مشابه» و «متفاوت» فقط انتخاب‌گر GiftProduct هستند،
 * «پک» مجموعه‌ای از اجزای Offer است و «انتخاب» مجموعه‌ای محدود با تعداد انتخاب.
 * اتحاد `PreviewRewardKind` اینجا گسترش نمی‌یابد تا واژه‌نامه/ویرایشگر پایدار بماند؛
 * حالت هدیه از دادهٔ همان `gift-line` استنتاج می‌شود.
 */
export type PreviewGiftMode = "same" | "different" | "pack" | "choice";

export type PreviewGiftComponent = { offerId: string; quantity: number; unitPriceMinor: number };

export type PreviewReward =
  | (PreviewRewardBase & { kind: "line-percentage"; percentageBps: number; capMinor: number | null; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "line-fixed"; amountMinor: number; capMinor?: number | null; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "line-target-price"; priceMinor: number; target: PreviewLineSelector })
  | (PreviewRewardBase & { kind: "cart-fixed"; amountMinor: number; minSubtotalMinor: number | null })
  | (PreviewRewardBase & { kind: "cart-percentage"; percentageBps: number; capMinor: number | null; minSubtotalMinor: number | null })
  | (PreviewRewardBase & { kind: "quantity-tier"; tiers: PreviewTierRow[]; target: PreviewLineSelector; mode?: PreviewTierMode; repeatEvery?: number | null; repeatCap?: number | null })
  | (PreviewRewardBase & { kind: "spend-tier"; tiers: PreviewTierRow[]; mode?: PreviewTierMode; repeatEvery?: number | null; repeatCap?: number | null })
  | (PreviewRewardBase & { kind: "nth-item"; n: number; selector: "cheapest" | "most-expensive"; percentageBps: number; target: PreviewLineSelector })
  | (PreviewRewardBase & {
      kind: "gift-line";
      giftMode?: PreviewGiftMode;
      triggerQty: number;
      giftVariantId: string;
      giftQty: number;
      giftUnitPriceMinor: number;
      inventoryPolicy: "reserve" | "skip-if-unavailable";
      target: PreviewLineSelector;
      /** انتخاب هدیه: فهرست محدود Offers مجاز و تعداد انتخاب. */
      choices?: string[];
      chooseCount?: number | null;
      /** پک هدیه: اجزای Offer با مقدار و مبلغ واحد صریح. */
      components?: PreviewGiftComponent[];
    })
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

/**
 * حالت واقعی یک هدیه از دادهٔ خودش. `gift-line` بدون نشانه صریح «متفاوت» است؛
 * فقط پک/انتخاب/مشابه وقتی اعلام شوند معنا پیدا می‌کنند.
 */
export function previewGiftMode(reward: PreviewReward): PreviewGiftMode | null {
  // A paid economic bundle is NOT a gift shape; only gift-line carries same/different/pack/choice.
  if (reward.kind !== "gift-line") return null;
  if (reward.giftMode) return reward.giftMode;
  if ((reward.choices?.length ?? 0) > 0) return "choice";
  if ((reward.components?.length ?? 0) > 0) return "pack";
  return "different";
}

/**
 * خانوادهٔ سود یک reward با توجه به شکل واقعی آن (نه فقط نوع). این تابع
 * `previewBenefitFamily` را برای نُه سود کامل می‌کند: پک و انتخاب هدیه
 * خانوادهٔ جداگانه دارند هرچند نوع reward همان `gift-line` است.
 */
export function previewRewardBenefit(reward: PreviewReward): PreviewBenefitFamily | null {
  if (reward.kind === "gift-line") {
    const mode = previewGiftMode(reward);
    if (mode === "pack") return "gift-bundle";
    if (mode === "choice") return "gift-choice";
    return "gift-product";
  }
  // P14 bundle target price is SetPrice on a multi-Offer set (proposal), never a GiftBundle.
  if (reward.kind === "bundle-price") return "set-price";
  return previewBenefitFamily(reward.kind);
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
      return { kind, id, funding, target, tiers: [{ ...previewNewTierRow(`${id}-t1`, 3, null), maxQuantity: 6 }, previewNewTierRow(`${id}-t2`, 6, null)] };
    case "spend-tier":
      return { kind, id, funding, tiers: [{ ...previewNewTierRow(`${id}-t1`, null, 5000000), maxSubtotalMinor: 10000000 }, previewNewTierRow(`${id}-t2`, null, 10000000)] };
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

export type PreviewLineAllocation = { lineId: string; amountMinor: number };

export type PreviewGiftAward = {
  key: string;
  kind: "offer" | "bundle";
  offerId?: string;
  bundleId?: string;
  bundleRevision?: number;
  quantity: number;
  productTitle: string;
  variantLabel?: string | null;
  sellerId: string;
  sellerName: string;
  authorization: "authorized" | "pending";
  provenance?: PreviewGiftProvenance;
  fixtureLabel?: string;
};

export type PreviewGiftChoiceOutcome = {
  status: "pending" | "awarded" | "rejected";
  selectedKey: string | null;
  code: string | null;
  availableKeys: string[];
  award?: PreviewGiftAward;
  awardQuantity?: 1;
  completeBundle?: boolean;
  evidence: string[];
};

export type PreviewRewardOutcome = {
  rewardId: string;
  kind: PreviewRewardKind;
  benefitMinor: number;
  /** فقط benefitهایی که به مبلغ قابل‌پرداخت اثر می‌گذارند در سبد اعمال می‌شوند. */
  affectsPayable: boolean;
  lineAllocations: PreviewLineAllocation[];
  /** Versioned tier-v2 gift awards with provenance; pending until an authoritative gift contract exists. */
  gifts?: import("./preview-tier-v2.ts").PreviewTierV2GiftAward[];
  /** Versioned unified all-gifts awards; pending when the authoritative contract is absent. */
  giftItems?: PreviewGiftAward[];
  /** Versioned customer-choice result (exactly one Offer unit or one complete Bundle instance). */
  giftChoice?: PreviewGiftChoiceOutcome;
  /** Completed repeat intervals applied to every configured gift row. */
  giftRepeatSets?: number;
  funding: PreviewFundedAmounts;
  points: number | null;
  /** Versioned credit only: net eligible merchandise after final payable discounts. */
  creditBasisMinor?: number;
  evidence: string[];
};

/** Live shipment quotes carry no seller attribution; mixed-seller scoped shipping discounts must fail closed. */
export const PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER = "BLOCKED_SHIPPING_QUOTE_SCOPE_CONTRACT";

export type PreviewRewardContext = {
  lines: readonly PreviewCartLine[];
  cartSubtotalMinor: number;
  shippingCostMinor: number;
  /** Cart sellers vs the seller subset covered by this reward context; absent means the context covers the cart. */
  shippingSellerScope?: { cartSellerIds: readonly string[]; contextSellerIds: readonly string[] } | null;
  facts: PreviewFacts;
  /** Explicit membership for a canonical common-price reward; absent means unresolved (fail closed). */
  memberOfferIds?: ReadonlySet<string> | null;
  /** Resolved Items-scope offer IDs for scoped rules; absent on legacy authoring. */
  scopeOfferIds?: ReadonlySet<string>;
  /** True only when an authoritative gift contract exists (isolated harness tests opt in explicitly). */
  giftContractAvailable?: boolean;
  /** Isolated labelled fixture harness switch; never enabled by production UI. */
  giftFixtureAllowed?: boolean;
  /** Customer single-choice selection keys for the choice gift benefit (more than one is rejected). */
  giftSelectedKeys?: readonly string[];
  /** Current authoritative candidate view used to revalidate the customer choice at reservation time. */
  giftCurrentCandidates?: readonly PreviewGiftCandidate[];
  /** Final payable merchandise discounts per line after all payable rewards; required as the versioned credit net basis. */
  finalLineDiscountsMinor?: ReadonlyMap<string, number>;
  /** Explicit v2 per-tier caps for the reward under evaluation (tier id → cap set); absent means uncapped. */
  tierCaps?: Record<string, Record<string, import("./preview-limits-model.ts").PreviewTierCapSet>>;
};

