/**
 * OWNER-LIMITS-FORM-FINAL — یک مدل خالص و نسخه‌دار محدودیت‌های طراحی‌پیش‌نمایش.
 *
 * تنها منبعِ حقیقت برای فرم محدودیت‌ها، اعتبارسنجی، رفت‌وبرگشت پیش‌نویس، شبیه‌ساز و اثرانگشت.
 * پیکربندی صریح v2 بر فرافکنی‌های قدیمی (`PreviewLimits`/`finalLimits`) مقدم است؛ فیلدهای قدیمی
 * برای سازگاری خوانده می‌شوند و هرگز بازنویسی نمی‌شوند. هیچ شمارندهٔ واقعی ساخته نمی‌شود.
 */
import type { PreviewCampaign, PreviewLimits } from "./preview-model-campaign.ts";
import type { PreviewFinalLimits } from "./preview-model-final-preview.ts";
import type { PreviewReward, PreviewRewardKind } from "./preview-model-rewards.ts";
import { previewTierBenefits, previewTierGiftKey } from "./preview-model-tiers.ts";

export const PREVIEW_LIMITS_VERSION = 2;

/** واحد طبیعیِ سقف هر مزیت؛ مبلغ/تعداد/امتیاز هرگز با هم جمع نمی‌شوند. */
export type PreviewCapUnit = "money" | "count" | "points";

export type PreviewBenefitCap = {
  unit: PreviewCapUnit;
  /** Server-owned tier cap identity; absent for new rows. */
  capId?: string;
  /** null یعنی «بدون محدودیت»؛ صفر یعنی «هیچ ظرفیتی». */
  amount: number | null;
};

export type PreviewCustomerPeriod = "campaign" | "day" | "week" | "month";

export type PreviewBudgetConfig = {
  mode: "limited" | "unlimited";
  /** فقط وقتی mode==="limited" معنا دارد؛ null یعنی ورودی خالی/نامعتبر (باید مسدود کند). */
  capMinor: number | null;
};

export type PreviewTierCapSet = {
  /** سقف مستقل هر سود درون پله، بر اساس شناسهٔ پایدار سود پله. */
  benefitCaps: Record<string, PreviewBenefitCap>;
  /** سقف جمعیِ واحدِ پولی برای پله؛ فقط وقتی چند نتیجهٔ پولی دارد. */
  aggregateMinor: number | null;
  aggregateCapId?: string;
};

export type PreviewFunderKind = "platform" | "partner" | "seller";

export type PreviewFunderLimit = {
  /** کلید پایدار: "platform" | "partner:<id>" | "seller:*" | "seller:<id>" */
  key: string;
  limitId?: string;
  kind: PreviewFunderKind;
  identityId: string | null;
  /** حداکثر سهم تأمین‌شده در کل کمپین؛ null یعنی بدون محدودیت. */
  capMinor: number | null;
};

export type PreviewLimitsV2 = {
  version: typeof PREVIEW_LIMITS_VERSION;
  budget: PreviewBudgetConfig;
  maxOrders: number | null;
  maxUsesPerCustomer: number | null;
  maxMonetaryPerOrderMinor: number | null;
  perCustomerPeriod: PreviewCustomerPeriod;
  /** شناسهٔ پایدار مزیت → سقف واحدِ طبیعی آن مزیت. */
  benefitCaps: Record<string, PreviewBenefitCap>;
  /** شناسهٔ پایدار مزیت → شناسهٔ پایدار پله → سقف‌های پله. */
  tierCaps: Record<string, Record<string, PreviewTierCapSet>>;
  funderLimits: PreviewFunderLimit[];
};

/** پیکربندی خالی و صریح؛ هیچ مبلغ/شمارنده/فروشندهٔ ساختگی ندارد. */
export function previewDefaultLimitsV2(): PreviewLimitsV2 {
  return {
    version: PREVIEW_LIMITS_VERSION,
    budget: { mode: "limited", capMinor: null },
    maxOrders: null,
    maxUsesPerCustomer: null,
    perCustomerPeriod: "campaign",
    maxMonetaryPerOrderMinor: null,
    benefitCaps: {},
    tierCaps: {},
    funderLimits: [],
  };
}

export function previewIsLimitsV2(value: unknown): value is PreviewLimitsV2 {
  return Boolean(value && typeof value === "object" && (value as { version?: unknown }).version === PREVIEW_LIMITS_VERSION);
}

/** سقف پیش‌فرضِ واحدِ یک مزیت (پیش از نگاشت به فیلد موجود). */
export function previewBenefitCapUnit(kind: PreviewRewardKind): PreviewCapUnit | null {
  switch (kind) {
    case "gift-line":
      return "count";
    case "loyalty-points":
      return "points";
    case "line-percentage":
    case "line-fixed":
    case "line-target-price":
    case "cart-fixed":
    case "cart-percentage":
    case "quantity-tier":
    case "spend-tier":
    case "nth-item":
    case "bundle-price":
    case "shipping":
    case "deferred-credit":
    case "referral":
      return "money";
  }
}

/**
 * سقف پولیِ معتبر یک مزیت از منبع موجود (بدون ایجاد کنترل دوم):
 * درصد/ثابت از `capMinor`، اعتبار از `creditCapMinor`، قیمت‌ویژه از `specialPriceQtyCap`،
 * و بقیه از سقف صریح v2. برای مزیت‌هایی که فیلد موجود ندارند `undefined` یعنی «از v2 بخوان».
 */
export function previewExistingMoneyCap(reward: PreviewReward): number | null | undefined {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      return reward.capMinor;
    case "line-fixed":
      return reward.capMinor ?? null;
    case "deferred-credit":
      return reward.design?.creditVersion === 2 ? reward.design.creditCapMinor ?? null : undefined;
    default:
      return undefined;
  }
}

/** شناسهٔ پایدار و یکتای سود درون پله برای اتصال سقف؛ مستقل از مقدار و ترتیب آرایه. */
export function previewTierBenefitKey(tierId: string, benefit: { kind: string; giftOfferId?: string | null; giftBundleId?: string | null; giftBundleRevision?: number | null; giftQty?: number | null; percentageBps?: number | null; amountMinor?: number | null }, disambiguate = 0): string {
  const base = benefit.kind === "gift-pack" || benefit.kind === "gift-choice"
    ? `${tierId}:${benefit.kind}:${previewTierGiftKey({ giftOfferId: benefit.giftOfferId ?? null, giftBundleId: benefit.giftBundleId, giftBundleRevision: benefit.giftBundleRevision })}`
    : `${tierId}:${benefit.kind}`;
  return disambiguate > 0 ? `${base}#${disambiguate}` : base;
}

/** کلید قدیمیِ مقدارمحور (پیش از کلید پایدار)؛ فقط برای مهاجرت یکتا و خواندن سازگار. */
export function previewLegacyTierBenefitKey(tierId: string, benefit: { kind: string; giftOfferId?: string | null; percentageBps?: number | null; amountMinor?: number | null }): string {
  return benefit.kind === "gift-pack" || benefit.kind === "gift-choice"
    ? `${tierId}:${benefit.kind}:${benefit.giftOfferId ?? ""}`
    : `${tierId}:${benefit.kind}:${benefit.percentageBps ?? ""}:${benefit.amountMinor ?? ""}`;
}

type TierComponentLike = { kind: string; percentageBps?: number | null; amountMinor?: number | null; giftOfferId?: string | null };

/**
 * Resolve a tier component cap by stable key, falling back to a legacy value-derived key only when
 * that mapping is unambiguous (exactly one legacy key for this tier+kind and no conflicting stable
 * entry). Ambiguous or conflicting legacy caps are never merged or guessed.
 */
export function previewTierBenefitCapFor(set: PreviewTierCapSet | undefined, tierId: string, component: TierComponentLike): PreviewBenefitCap | null {
  if (!set) return null;
  const stableKey = previewTierBenefitKey(tierId, component);
  const direct = set.benefitCaps[stableKey];
  if (direct) return direct;
  if (component.kind !== "percentage" && component.kind !== "fixed") return null;
  const exactLegacy = set.benefitCaps[previewLegacyTierBenefitKey(tierId, component)];
  if (exactLegacy && set.benefitCaps[stableKey] === undefined) {
    const aliases = Object.keys(set.benefitCaps).filter((key) => key.startsWith(`${tierId}:${component.kind}:`));
    if (aliases.length === 1) return exactLegacy;
  }
  const aliases = Object.keys(set.benefitCaps).filter((key) => key.startsWith(`${tierId}:${component.kind}:`));
  return aliases.length === 1 ? set.benefitCaps[aliases[0]!] ?? null : null;
}

/** True when `key` is the legacy value-derived shape for a percentage/fixed component of `tierId`. */
function previewLegacyTierKeyKind(tierId: string, key: string): "percentage" | "fixed" | null {
  if (key.startsWith(`${tierId}:percentage:`)) return "percentage";
  if (key.startsWith(`${tierId}:fixed:`)) return "fixed";
  return null;
}

/**
 * Migrate legacy value-derived tier benefit caps to stable semantic keys only when unambiguous.
 * - A legacy key for a tier/kind with exactly one component and no stable target is renamed.
 * - A legacy key identical to an existing stable target is dropped only when unit+amount match
 *   (lossless duplicate); conflicting legacy caps are left untouched (never silently merged).
 * - Unknown/orphan legacy keys for absent components are preserved, never deleted.
 */
export function previewMigrateTierSet(
  tierId: string,
  set: PreviewTierCapSet,
  components: ReadonlyArray<TierComponentLike>,
): { set: PreviewTierCapSet; changed: boolean } {
  const stableKeys = new Set(components.map((component) => previewTierBenefitKey(tierId, component)));
  const kinds = new Set(components.filter((component) => component.kind === "percentage" || component.kind === "fixed").map((component) => component.kind));
  const next: Record<string, PreviewBenefitCap> = {};
  const legacyByKind = new Map<"percentage" | "fixed", string[]>();
  for (const key of Object.keys(set.benefitCaps)) {
    if (stableKeys.has(key)) continue;
    const kind = previewLegacyTierKeyKind(tierId, key);
    if (kind && kinds.has(kind)) legacyByKind.set(kind, [...(legacyByKind.get(kind) ?? []), key]);
  }
  let changed = false;
  const dropped = new Set<string>();
  for (const [kind, keys] of legacyByKind) {
    const target = previewTierBenefitKey(tierId, { kind });
    if (keys.length !== 1 || set.benefitCaps[target] !== undefined) continue;
    const legacyKey = keys[0]!;
    next[target] = set.benefitCaps[legacyKey]!;
    dropped.add(legacyKey);
    changed = true;
  }
  for (const [key, cap] of Object.entries(set.benefitCaps)) {
    if (dropped.has(key)) continue;
    const kind = previewLegacyTierKeyKind(tierId, key);
    if (kind && kinds.has(kind)) {
      const target = previewTierBenefitKey(tierId, { kind });
      const existing = set.benefitCaps[target];
      if (existing && existing.unit === cap.unit && existing.amount === cap.amount) {
        changed = true;
        continue; // exact duplicate of the stable cap: lossless drop
      }
    }
    next[key] = cap;
  }
  return { set: changed ? { ...set, benefitCaps: next } : set, changed };
}

/** Apply unambiguous legacy-key migration to every tier cap set of the given rewards. */
export function previewMigrateLimitsV2(limits: PreviewLimitsV2, rewards: readonly PreviewReward[]): PreviewLimitsV2 {
  let changed = false;
  const tierCaps: Record<string, Record<string, PreviewTierCapSet>> = {};
  for (const [rewardId, tiers] of Object.entries(limits.tierCaps)) {
    const reward = rewards.find((row) => row.id === rewardId);
    const nextTiers: Record<string, PreviewTierCapSet> = {};
    for (const [tierId, set] of Object.entries(tiers)) {
      const tier = reward && (reward.kind === "quantity-tier" || reward.kind === "spend-tier")
        ? reward.tiers.find((row) => row.id === tierId)
        : undefined;
      if (!tier) {
        nextTiers[tierId] = set;
        continue;
      }
      const migrated = previewMigrateTierSet(tierId, set, previewTierBenefits(tier));
      if (migrated.changed) changed = true;
      nextTiers[tierId] = migrated.set;
    }
    tierCaps[rewardId] = nextTiers;
  }
  return changed ? { ...limits, tierCaps } : limits;
}

export function previewFunderKey(kind: PreviewFunderKind, identityId: string | null): string {
  if (kind === "platform") return "platform";
  if (kind === "partner") return `partner:${identityId ?? ""}`;
  return identityId ? `seller:${identityId}` : "seller:*";
}

export function previewFunderLimitOf(limits: PreviewLimitsV2, kind: PreviewFunderKind, identityId: string | null): PreviewFunderLimit | null {
  const key = previewFunderKey(kind, identityId);
  return limits.funderLimits.find((row) => row.key === key) ?? null;
}

/** درج/به‌روزرسانی یک سقف تأمین‌کننده با کلید پایدار؛ سقف یتیم حذف نمی‌شود مگر شناسه عوض شود. */
export function previewUpsertFunderLimit(limits: PreviewLimitsV2, kind: PreviewFunderKind, identityId: string | null, capMinor: number | null): PreviewLimitsV2 {
  const key = previewFunderKey(kind, identityId);
  const next = limits.funderLimits.filter((row) => row.key !== key);
  const existing = limits.funderLimits.find(row => row.key === key);
  next.push({ ...existing, key, kind, identityId, capMinor });
  return { ...limits, funderLimits: next };
}

/** Remove a seller-specific override so that identity falls back to the shared seller default. */
export function previewRemoveFunderLimit(limits: PreviewLimitsV2, kind: PreviewFunderKind, identityId: string | null): PreviewLimitsV2 {
  const key = previewFunderKey(kind, identityId);
  return { ...limits, funderLimits: limits.funderLimits.filter((row) => row.key !== key) };
}

/** Read/set a per-benefit typed cap. null amount means "no limit" and the entry is dropped. */
export function previewSetBenefitCap(limits: PreviewLimitsV2, rewardId: string, unit: PreviewCapUnit, amount: number | null): PreviewLimitsV2 {
  const next = { ...limits.benefitCaps };
  if (amount === null) delete next[rewardId];
  else next[rewardId] = { unit, amount };
  return { ...limits, benefitCaps: next };
}

/** Read/set a per-tier, per-benefit cap keyed by the stable tier benefit identity. */
export function previewSetTierBenefitCap(limits: PreviewLimitsV2, rewardId: string, tierId: string, benefitKey: string, amount: number | null, unit: PreviewCapUnit = "money"): PreviewLimitsV2 {
  const set = limits.tierCaps[rewardId]?.[tierId] ?? { benefitCaps: {}, aggregateMinor: null };
  const benefitCaps = { ...set.benefitCaps };
  const legacyKind = previewLegacyTierKeyKind(tierId, benefitKey);
  const existing = benefitCaps[benefitKey];
  if (amount === null) {
    if (existing?.capId) benefitCaps[benefitKey] = { ...existing, unit, amount };
    else delete benefitCaps[benefitKey];
    // Clearing the authoritative cap must also clear its unambiguous legacy alias, never resurrect it.
    if (legacyKind === null) {
      const stableKind = benefitKey === `${tierId}:percentage` ? "percentage" : benefitKey === `${tierId}:fixed` ? "fixed" : null;
      if (stableKind) for (const key of Object.keys(benefitCaps)) if (previewLegacyTierKeyKind(tierId, key) === stableKind) delete benefitCaps[key];
    }
  } else {
    benefitCaps[benefitKey] = { ...existing, unit, amount };
    const stableKind = benefitKey === `${tierId}:percentage` ? "percentage" : benefitKey === `${tierId}:fixed` ? "fixed" : null;
    if (stableKind) {
      for (const key of Object.keys(benefitCaps)) {
        if (previewLegacyTierKeyKind(tierId, key) === stableKind) delete benefitCaps[key];
      }
    }
  }
  return withTierCapSet(limits, rewardId, tierId, { ...set, benefitCaps });
}

/** Read/set the aggregate monetary cap of one tier. */
export function previewSetTierAggregate(limits: PreviewLimitsV2, rewardId: string, tierId: string, amount: number | null): PreviewLimitsV2 {
  const set = limits.tierCaps[rewardId]?.[tierId] ?? { benefitCaps: {}, aggregateMinor: null };
  return withTierCapSet(limits, rewardId, tierId, { ...set, aggregateMinor: amount });
}

function withTierCapSet(limits: PreviewLimitsV2, rewardId: string, tierId: string, set: PreviewTierCapSet): PreviewLimitsV2 {
  const perReward = { ...(limits.tierCaps[rewardId] ?? {}) };
  const empty = Object.keys(set.benefitCaps).length === 0 && set.aggregateMinor === null && !set.aggregateCapId;
  if (empty) delete perReward[tierId];
  else perReward[tierId] = set;
  const tierCaps = { ...limits.tierCaps };
  if (Object.keys(perReward).length === 0) delete tierCaps[rewardId];
  else tierCaps[rewardId] = perReward;
  return { ...limits, tierCaps };
}

export function previewTierBenefitCapOf(limits: PreviewLimitsV2, rewardId: string, tierId: string, benefitKey: string): number | null {
  return limits.tierCaps[rewardId]?.[tierId]?.benefitCaps[benefitKey]?.amount ?? null;
}

export function previewTierAggregateOf(limits: PreviewLimitsV2, rewardId: string, tierId: string): number | null {
  return limits.tierCaps[rewardId]?.[tierId]?.aggregateMinor ?? null;
}

/* ————————————————————— resolver: فرافکنی قدیمی + برندهٔ v2 ————————————————————— */

export type PreviewResolvedLimits = {
  source: "v2" | "legacy";
  budgetMode: "limited" | "unlimited";
  budgetCapMinor: number | null;
  /** مصرف/رزرو فقط از واقعیت‌های سناریوی شبیه‌سازی (نه یک دفتر دوم). */
  budgetConsumedMinor: number;
  budgetReservedMinor: number;
  maxOrders: number | null;
  usedOrders: number;
  maxUsesPerCustomer: number | null;
  usedByCustomer: number;
  customerPeriod: PreviewCustomerPeriod;
  maxMonetaryPerOrderMinor: number | null;
  minPriceFloorMinor: number | null;
  benefits: Record<string, PreviewBenefitCap>;
  tiers: Record<string, Record<string, PreviewTierCapSet>>;
  funderLimits: PreviewFunderLimit[];
  /** Persisted legacy authoring semantics retained in the projection (never rewritten). */
  legacyBehavior: "reject" | "partial" | null;
  legacySellerLimits: PreviewFinalLimits["sellerLimits"];
  legacyRewardQtyCap: number | null;
  legacyBudgetPeriod: PreviewFinalLimits["budgetPeriod"] | null;
  /** Material legacy fields the v2 form cannot represent; conversion requires explicit acknowledgement. */
  legacyGaps: string[];
};

function previewLegacyPeriod(period: PreviewFinalLimits["perCustomerPeriod"] | undefined): PreviewCustomerPeriod {
  if (period === "day" || period === "month") return period;
  // «order» و «campaign» هر دو پنجرهٔ عمر کمپین را حفظ می‌کنند؛ سیاست قدیمی بازنویسی نمی‌شود.
  return "campaign";
}

/** Material legacy-only fields that are not representable in the v2 form. */
export function previewLegacyConversionGaps(campaign: PreviewCampaign): string[] {
  const final = campaign.finalLimits;
  if (!final) return [];
  const gaps: string[] = [];
  if (final.budgetPeriod !== "campaign") gaps.push(`budget-period:${final.budgetPeriod}`);
  if ((final.sellerLimits?.length ?? 0) > 0) gaps.push(`seller-limits:${final.sellerLimits!.length}`);
  if (final.rewardQtyCap !== null) gaps.push(`reward-qty-cap:${final.rewardQtyCap}`);
  if (final.behavior !== "reject") gaps.push(`behavior:${final.behavior}`);
  if (final.perCustomerPeriod === "order") gaps.push("customer-period:order");
  return gaps;
}

/** فرافکنیِ خواندنیِ فیلدهای قدیمی برای کمپین‌هایی که هرگز v2 نساخته‌اند. */
export function previewLegacyLimitsProjection(campaign: PreviewCampaign): PreviewResolvedLimits {
  const legacy: PreviewLimits = campaign.limits;
  const final = campaign.finalLimits;
  return {
    source: "legacy",
    budgetMode: final?.budgetMode ?? (legacy.budgetMinor !== null ? "limited" : "unlimited"),
    budgetCapMinor: final ? final.budgetMinor : legacy.budgetMinor,
    budgetConsumedMinor: legacy.consumedMinor,
    budgetReservedMinor: final?.reservedMinor ?? 0,
    maxOrders: final?.totalCap ?? legacy.totalRedemptionsCap,
    usedOrders: legacy.usedTotal,
    maxUsesPerCustomer: final?.perCustomerCap ?? legacy.perCustomerCap,
    usedByCustomer: legacy.usedByCustomer,
    customerPeriod: previewLegacyPeriod(final?.perCustomerPeriod),
    maxMonetaryPerOrderMinor: final?.benefitAmountCapMinor ?? null,
    minPriceFloorMinor: legacy.minPriceFloorMinor,
    benefits: {},
    tiers: {},
    funderLimits: [],
    legacyBehavior: final?.behavior ?? null,
    legacySellerLimits: final?.sellerLimits ?? [],
    legacyRewardQtyCap: final?.rewardQtyCap ?? null,
    legacyBudgetPeriod: final?.budgetPeriod ?? null,
    legacyGaps: previewLegacyConversionGaps(campaign),
  };
}

/**
 * تنها resolver نسخه‌دار: پیکربندی صریح v2 برنده است؛ در نبود آن فرافکنی قدیمی، شامل
 * minPriceFloor و سقف‌های مصرف قدیمی، بدون میn ساختگی و بدون تبدیل نامحدود به صفر.
 */
export function previewResolveLimits(campaign: PreviewCampaign): PreviewResolvedLimits {
  const v2 = campaign.limitsV2;
  if (!previewIsLimitsV2(v2)) return previewLegacyLimitsProjection(campaign);
  return {
    source: "v2",
    budgetMode: v2.budget.mode,
    budgetCapMinor: v2.budget.mode === "limited" ? v2.budget.capMinor : null,
    // شمارنده‌های سناریو همان واقعیت‌های قدیمیِ باقی‌مانده‌اند؛ v2 دفتر دومی نمی‌سازد.
    budgetConsumedMinor: campaign.limits.consumedMinor,
    budgetReservedMinor: campaign.finalLimits?.reservedMinor ?? 0,
    maxOrders: v2.maxOrders,
    usedOrders: campaign.limits.usedTotal,
    maxUsesPerCustomer: v2.maxUsesPerCustomer,
    usedByCustomer: campaign.limits.usedByCustomer,
    customerPeriod: v2.perCustomerPeriod,
    maxMonetaryPerOrderMinor: v2.maxMonetaryPerOrderMinor,
    minPriceFloorMinor: campaign.limits.minPriceFloorMinor,
    benefits: v2.benefitCaps,
    tiers: v2.tierCaps,
    funderLimits: v2.funderLimits,
    legacyBehavior: campaign.finalLimits?.behavior ?? null,
    legacySellerLimits: campaign.finalLimits?.sellerLimits ?? [],
    legacyRewardQtyCap: campaign.finalLimits?.rewardQtyCap ?? null,
    legacyBudgetPeriod: campaign.finalLimits?.budgetPeriod ?? null,
    legacyGaps: [],
  };
}

/** Deterministic campaign-calendar bucket key (UTC, within [validFrom, validTo]) for a customer period. */
export function previewCustomerPeriodBucket(
  campaign: { validFrom: string; validTo: string },
  period: Exclude<PreviewCustomerPeriod, "campaign">,
  nowIso: string,
): string | null {
  const now = Date.parse(nowIso);
  const from = Date.parse(campaign.validFrom);
  const to = Date.parse(campaign.validTo);
  if (!Number.isFinite(now) || !Number.isFinite(from) || !Number.isFinite(to) || now < from || now > to) return null;
  const dayMs = 86_400_000;
  const days = Math.floor((now - from) / dayMs);
  if (period === "day") return `day:${days}`;
  if (period === "week") return `week:${Math.floor(days / 7)}`;
  const fromDate = new Date(from);
  const nowDate = new Date(now);
  const monthIndex = (nowDate.getUTCFullYear() - fromDate.getUTCFullYear()) * 12 + (nowDate.getUTCMonth() - fromDate.getUTCMonth());
  return `month:${monthIndex}`;
}

/**
 * Explicit legacy→v2 seed for the owner form. Only the representable fields are copied; reward-level
 * caps stay authoritative in their existing fields (`previewExistingMoneyCap`) and no v2 benefit/tier/
 * funder cap is invented. Used solely after the owner confirms the conversion.
 */
export function previewSeedLimitsV2FromLegacy(campaign: PreviewCampaign): PreviewLimitsV2 {
  const legacy = previewLegacyLimitsProjection(campaign);
  return {
    version: PREVIEW_LIMITS_VERSION,
    // The last entered amount is retained even while unlimited so switching back is lossless.
    budget: { mode: legacy.budgetMode, capMinor: legacy.budgetCapMinor },
    maxOrders: legacy.maxOrders,
    maxUsesPerCustomer: legacy.maxUsesPerCustomer,
    perCustomerPeriod: legacy.customerPeriod,
    maxMonetaryPerOrderMinor: legacy.maxMonetaryPerOrderMinor,
    benefitCaps: {},
    tierCaps: {},
    funderLimits: [],
  };
}

/**
 * Prune/remap limits when a benefit is cloned or deleted: caps follow their reward id, and any cap
 * left on a reward that no longer exists (or no longer has that tier) is removed so it can never
 * leak to another reward/tier. Mirrors the accepted benefitClone/prune behaviour.
 */
export function previewPruneLimitsV2(
  limits: PreviewLimitsV2 | undefined,
  rewards: readonly PreviewReward[],
  idMap: Record<string, string> = {},
): PreviewLimitsV2 | undefined {
  if (!limits) return undefined;
  const rewardIds = new Set(rewards.map((reward) => reward.id));
  const tierIds = new Map(rewards.map((reward) => [reward.id, new Set(
    reward.kind === "quantity-tier" || reward.kind === "spend-tier" ? reward.tiers.map((tier) => tier.id) : [],
  )]));
  const benefitCaps: Record<string, PreviewBenefitCap> = {};
  for (const [oldId, cap] of Object.entries(limits.benefitCaps)) {
    const id = idMap[oldId] ?? oldId;
    if (rewardIds.has(id)) benefitCaps[id] = cap;
  }
  const tierCaps: Record<string, Record<string, PreviewTierCapSet>> = {};
  for (const [oldRewardId, tiers] of Object.entries(limits.tierCaps)) {
    const rewardId = idMap[oldRewardId] ?? oldRewardId;
    const validTiers = tierIds.get(rewardId);
    if (!validTiers) continue;
    const kept: Record<string, PreviewTierCapSet> = {};
    for (const [tierId, set] of Object.entries(tiers)) {
      if (validTiers.has(tierId)) kept[tierId] = set;
    }
    if (Object.keys(kept).length > 0) tierCaps[rewardId] = kept;
  }
  return previewMigrateLimitsV2({ ...limits, benefitCaps, tierCaps }, rewards);
}

/* ————————————————————— اعتبارسنجی ————————————————————— */

export type PreviewLimitIssueCode =
  | "budget-blank"
  | "budget-invalid"
  | "budget-negative"
  | "budget-precision"
  | "orders-invalid"
  | "uses-invalid"
  | "order-money-invalid"
  | "order-money-negative"
  | "order-money-precision"
  | "benefit-invalid"
  | "benefit-negative"
  | "benefit-precision"
  | "tier-invalid"
  | "tier-negative"
  | "tier-precision"
  | "funder-invalid"
  | "funder-negative"
  | "funder-precision";

export type PreviewLimitIssue = { code: PreviewLimitIssueCode; target?: string };

function isSafeNonNegativeInteger(value: number | null): boolean {
  return value === null || (Number.isSafeInteger(value) && value >= 0);
}

/** اعتبارسنجی خالص v2: مبلغ‌ها دقیق در واحد خرد هستند، تعدادها عدد صحیح نامنفی. */
export function previewLimitsV2Issues(limits: PreviewLimitsV2): PreviewLimitIssue[] {
  const issues: PreviewLimitIssue[] = [];
  if (limits.budget.mode === "limited") {
    const cap = limits.budget.capMinor;
    if (cap === null) issues.push({ code: "budget-blank", target: "budget" });
    else if (!Number.isSafeInteger(cap)) issues.push({ code: cap < 0 ? "budget-negative" : "budget-invalid", target: "budget" });
    else if (cap < 0) issues.push({ code: "budget-negative", target: "budget" });
  }
  if (!isSafeNonNegativeInteger(limits.maxOrders)) issues.push({ code: "orders-invalid", target: "orders" });
  if (!isSafeNonNegativeInteger(limits.maxUsesPerCustomer)) issues.push({ code: "uses-invalid", target: "uses" });
  if (limits.maxMonetaryPerOrderMinor !== null && (!Number.isSafeInteger(limits.maxMonetaryPerOrderMinor) || limits.maxMonetaryPerOrderMinor < 0)) {
    issues.push({ code: "order-money-invalid", target: "order-money" });
  }
  for (const [id, cap] of Object.entries(limits.benefitCaps)) {
    if (cap.amount === null) continue;
    const valid = cap.unit === "points" || cap.unit === "count" ? isSafeNonNegativeInteger(cap.amount) : Number.isSafeInteger(cap.amount) && cap.amount >= 0;
    if (!valid) issues.push({ code: cap.amount < 0 ? "benefit-negative" : "benefit-invalid", target: id });
  }
  for (const [rewardId, tiers] of Object.entries(limits.tierCaps)) {
    for (const [tierId, set] of Object.entries(tiers)) {
      if (set.aggregateMinor !== null && (!Number.isSafeInteger(set.aggregateMinor) || set.aggregateMinor < 0)) {
        issues.push({ code: "tier-invalid", target: `${rewardId}:${tierId}` });
      }
      for (const cap of Object.values(set.benefitCaps)) {
        if (cap.amount === null) continue;
        const valid = cap.unit === "points" || cap.unit === "count" ? isSafeNonNegativeInteger(cap.amount) : Number.isSafeInteger(cap.amount) && cap.amount >= 0;
        if (!valid) issues.push({ code: cap.amount < 0 ? "tier-negative" : "tier-invalid", target: `${rewardId}:${tierId}` });
      }
    }
  }
  for (const row of limits.funderLimits) {
    if (row.capMinor !== null && (!Number.isSafeInteger(row.capMinor) || row.capMinor < 0)) {
      issues.push({ code: row.capMinor < 0 ? "funder-negative" : "funder-invalid", target: row.key });
    }
  }
  return issues;
}

/** اعتبارسنجی یکپارچه: v2 یا فرافکنی قدیمی را می‌سنجد تا فرم/ذخیره/شبیه‌سازی یک حکم بگیرند. */
export function previewResolvedLimitIssues(campaign: PreviewCampaign): PreviewLimitIssue[] {
  const v2 = campaign.limitsV2;
  if (previewIsLimitsV2(v2)) return previewLimitsV2Issues(v2);
  const legacy = campaign.finalLimits;
  if (!legacy) return [];
  const issues: PreviewLimitIssue[] = [];
  if (legacy.budgetMode === "limited" && legacy.budgetMinor === null) issues.push({ code: "budget-blank", target: "budget" });
  if (legacy.budgetMinor !== null && (!Number.isSafeInteger(legacy.budgetMinor) || legacy.budgetMinor < 0)) issues.push({ code: "budget-negative", target: "budget" });
  if (legacy.totalCap !== null && !isSafeNonNegativeInteger(legacy.totalCap)) issues.push({ code: "orders-invalid", target: "orders" });
  if (legacy.perCustomerCap !== null && !isSafeNonNegativeInteger(legacy.perCustomerCap)) issues.push({ code: "uses-invalid", target: "uses" });
  if (legacy.benefitAmountCapMinor !== null && (!Number.isSafeInteger(legacy.benefitAmountCapMinor) || legacy.benefitAmountCapMinor < 0)) issues.push({ code: "order-money-invalid", target: "order-money" });
  return issues;
}

/** ظرفیت آزاد بودجه؛ null یعنی نامحدود. رزرو/مصرف فقط از سناریو، بدون تفریق دوبارهٔ آزادشده. */
export function previewBudgetCapacity(resolved: PreviewResolvedLimits): number | null {
  if (resolved.budgetMode !== "limited" || resolved.budgetCapMinor === null) return null;
  return Math.max(0, resolved.budgetCapMinor - resolved.budgetConsumedMinor - resolved.budgetReservedMinor);
}

/* ————————————————————— سقف تعهد تأمین‌کننده ————————————————————— */

export type PreviewFunderRemaining = {
  platform: number | null;
  seller: Map<string, number | null>;
  /** سقف «پیش‌فرض هر فروشنده» — یک سقف برای هر فروشنده، نه یک استخر مشترک. */
  sellerDefault: number | null;
  /** مصرف‌شدهٔ هر فروشنده در برابر پیش‌فرض، تا سقف پیش‌فرض برای هر فروشنده مستقل بماند. */
  sellerUsed: Map<string, number>;
  partner: Map<string, number | null>;
};

/** سقف تعهد اولیهٔ هر تأمین‌کننده از پیکربندیِ صریح؛ null یعنی بدون محدودیت. */
export function previewInitialFunderRemaining(limits: PreviewLimitsV2): PreviewFunderRemaining {
  const seller = new Map<string, number | null>();
  const partner = new Map<string, number | null>();
  const sellerUsed = new Map<string, number>();
  let platform: number | null = null;
  let sellerDefault: number | null = null;
  for (const row of limits.funderLimits) {
    if (row.kind === "platform") platform = row.capMinor;
    else if (row.kind === "seller" && row.identityId === null) sellerDefault = row.capMinor;
    else if (row.kind === "seller" && row.identityId) seller.set(row.identityId, row.capMinor);
    else if (row.kind === "partner" && row.identityId) partner.set(row.identityId, row.capMinor);
  }
  return { platform, seller, sellerDefault, sellerUsed, partner };
}

/**
 * Whether the complete funder obligations can cover `amountMinor`. Budget/provider caps apply to
 * FINAL cost (the post-largest-remainder shares), so exactness is checked against those shares.
 */
export function previewFunderCapacityCovers(
  remaining: PreviewFunderRemaining,
  funding: { platformMinor: number; sellerMinor: number; partnerMinor: number },
  sellerShares: ReadonlyArray<{ sellerId: string; amountMinor: number }>,
  partnerShares: ReadonlyArray<{ partnerId: string; amountMinor: number }>,
): boolean {
  const within = (cap: number | null | undefined, need: number) => cap === null || cap === undefined || need <= cap;
  if (!within(remaining.platform, funding.platformMinor)) return false;
  if (funding.sellerMinor > 0) {
    // Each actual selling party independently; an explicit override replaces the default for that
    // identity, while the shared default is consumed per seller (never a single shared pool).
    for (const row of sellerShares) {
      const cap = remaining.seller.has(row.sellerId)
        ? remaining.seller.get(row.sellerId)!
        : remaining.sellerDefault === null
          ? null
          : Math.max(0, remaining.sellerDefault - (remaining.sellerUsed.get(row.sellerId) ?? 0));
      if (!within(cap, row.amountMinor)) return false;
    }
    // A seller share with no attributable line cannot be proven within capacity.
    if (sellerShares.reduce((sum, row) => sum + row.amountMinor, 0) !== funding.sellerMinor) return false;
  }
  if ((remaining.partner.size > 0 || partnerShares.length > 0)
    && partnerShares.reduce((sum, row) => sum + row.amountMinor, 0) !== funding.partnerMinor) return false;
  for (const row of partnerShares) {
    if (!within(remaining.partner.get(row.partnerId), row.amountMinor)) return false;
  }
  return true;
}

/** Deep copy of remaining funder capacity so a combined obligation can be tested before consuming. */
export function previewCloneFunderRemaining(remaining: PreviewFunderRemaining): PreviewFunderRemaining {
  return {
    platform: remaining.platform,
    seller: new Map(remaining.seller),
    sellerDefault: remaining.sellerDefault,
    sellerUsed: new Map(remaining.sellerUsed),
    partner: new Map(remaining.partner),
  };
}

/** Subtract a fired award's actual per-funder shares from remaining capacity. */
export function previewConsumeFunderRemaining(
  remaining: PreviewFunderRemaining,
  funding: { platformMinor: number; sellerMinor: number; partnerMinor: number },
  sellerShares: ReadonlyArray<{ sellerId: string; amountMinor: number }>,
  partnerShares: ReadonlyArray<{ partnerId: string; amountMinor: number }>,
): void {
  if (remaining.platform !== null) remaining.platform = Math.max(0, remaining.platform - funding.platformMinor);
  for (const row of sellerShares) {
    if (remaining.seller.has(row.sellerId)) {
      const cap = remaining.seller.get(row.sellerId);
      if (cap != null) remaining.seller.set(row.sellerId, Math.max(0, cap - row.amountMinor));
    } else if (remaining.sellerDefault !== null) {
      remaining.sellerUsed.set(row.sellerId, (remaining.sellerUsed.get(row.sellerId) ?? 0) + row.amountMinor);
    }
  }
  for (const row of partnerShares) {
    const cap = remaining.partner.get(row.partnerId);
    if (cap != null) remaining.partner.set(row.partnerId, Math.max(0, cap - row.amountMinor));
  }
}

