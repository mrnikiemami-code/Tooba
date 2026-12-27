/**
 * TOOBA-PROMOTION-P0 — کمپین، سقف‌ها، stacking، دامنه و کپی/نسخهٔ انتشار.
 */
import type { PreviewLocalizedText } from "./preview-model-base.ts";
import type { PreviewCartLine, PreviewLineSelector } from "./preview-model-cart.ts";
import { previewSelectLines } from "./preview-model-cart.ts";
import type { PreviewConditionNode, PreviewPredicateValue, PreviewTreeIssue } from "./preview-model-conditions.ts";
import { previewTreeIssues } from "./preview-model-conditions.ts";
import { ownerConditionClone } from "./preview-owner-conditions.ts";
import type { PreviewFacts } from "./preview-model-eval.ts";
import type { PreviewFundingSplit } from "./preview-model-money.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { PreviewParticipationState } from "./preview-model-participation.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import type { PreviewCustomerTarget } from "./preview-model-customers.ts";
import { previewCloneCustomerTarget, previewEmptyCustomerTarget } from "./preview-model-customers.ts";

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

/**
 * حالت انتخاب دامنه: همهٔ دامنهٔ مجاز، فیلتر پویا، یا فهرست مستقیم.
 * این مدل «دامنهٔ شرط» و «دامنهٔ سود» را جدا نگه می‌دارد و dynamic/frozen را صریح می‌کند.
 */
export type PreviewScopeMode = "all" | "filter" | "direct";

export type PreviewScopeDefinition = {
  mode: PreviewScopeMode;
  selector: PreviewLineSelector;
  /** حذف همیشه مقدم بر هر مبناست. */
  exclusions: string[];
  /** `true` یعنی پویا (همه/فیلتر)؛ `false` یعنی snapshot مستقیم. */
  dynamic: boolean;
};

/**
 * Compatibility view for internal readers (simulation, revision snapshot). The campaign is the one
 * authoritative authoring unit: it owns exactly one condition tree and one benefits collection.
 * This type is never an authoring surface and has no name/lifecycle of its own.
 */
export type PreviewRule = {
  id: string;
  name?: string;
  condition: PreviewConditionNode;
  rewards: PreviewReward[];
  /** Centralized rule item scope (Items tab); absent only for legacy campaign-level fixtures. */
  itemScope?: PreviewItemScope;
};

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

/** حالت یک انتخاب‌گر: همه، فیلتر شرطی، یا فهرست مستقیم. */
export function previewScopeModeOf(selector: PreviewLineSelector): PreviewScopeMode {
  if (selector.kind === "all") return "all";
  if (selector.kind === "condition") return "filter";
  return "direct";
}

/** دامنهٔ همه/فیلتر پویاست؛ فقط فهرست مستقیم snapshot منجمد است. */
export function previewScopeIsDynamic(selector: PreviewLineSelector): boolean {
  return selector.kind === "all" || selector.kind === "condition";
}

/** ساخت تعریف دامنه از انتخاب‌گر؛ `dynamic` را می‌توان صریح بازنویسی کرد. */
export function previewScopeFromSelector(
  selector: PreviewLineSelector,
  exclusions: readonly string[] = [],
  dynamic?: boolean,
): PreviewScopeDefinition {
  return {
    mode: previewScopeModeOf(selector),
    selector,
    exclusions: [...exclusions],
    dynamic: dynamic ?? previewScopeIsDynamic(selector),
  };
}

/** ارزیابی دامنه: استثناها بر هر مبنا مقدم‌اند. */
export function previewScopeLines(
  definition: PreviewScopeDefinition,
  lines: readonly PreviewCartLine[],
  facts?: PreviewFacts,
): PreviewCartLine[] {
  const excludeIds = [...(definition.selector.excludeIds ?? []), ...definition.exclusions];
  return previewSelectLines({ ...definition.selector, excludeIds } as PreviewLineSelector, lines, facts);
}

/** دامنهٔ شرط/سود مؤثر کمپین برای بازبینی؛ نبودشان یعنی «همان انتخاب‌گر پاداش». */
export function previewCampaignScopes(campaign: PreviewCampaign): {
  qualifying: PreviewScopeDefinition | null;
  benefit: PreviewScopeDefinition | null;
} {
  return { qualifying: campaign.qualifyingScope ?? null, benefit: campaign.benefitScope ?? null };
}

export type PreviewCampaign = {
  id: string;
  version: number;
  names: PreviewLocalizedText;
  patternId: string;
  description?: string;
  /** Stable Pricing reference code; absent on legacy IRR fixtures. */
  currencyCode?: string;
  /** Preview ownership is separate from eligibility; null denotes platform. */
  ownerSellerId?: string | null;
  status: PreviewCampaignStatus;
  validFrom: string;
  validTo: string;
  /** Mirror of the active rule condition (legacy consumers/read-only compatibility). */
  condition: PreviewConditionNode;
  /** Independent rules with stable RuleId; absent on legacy single-rule fixtures. */
  rules?: PreviewRule[];
  /** Active rule shown in Items/Conditions/Benefits; keyed by stable RuleId. */
  activeRuleId?: string;
  /** Fixture-simulated campaign participation responses (preview only). */
  participation?: PreviewParticipationState;
  /** Single authoritative campaign-level benefits collection. */
  rewards: PreviewReward[];
  stacking: PreviewStackingPolicy;
  priority: number;
  exclusiveGroup: string | null;
  limits: PreviewLimits;
  /** S11-A final design: single combination checkbox (default off) and preview-only funding/limits state. */
  combinableWithCampaigns?: boolean;
  /** S11 F04: eligible gift suppliers may propose a replacement from their own eligible items; admin approval required. */
  allowSellerGiftReplacement?: boolean;
  fundingPlan?: import("./preview-model-final-preview.ts").PreviewFundingPlan;
  benefitFunding?: Record<string, import("./preview-model-final-preview.ts").PreviewFundingPlan>;
  /** Explicit v2 funding intent; legacy campaigns leave this absent and keep their historical split. */
  fundingPlanV2?: import("./preview-funding-model.ts").PreviewFundingPlanV2;
  /** Read-only server snapshot, never included in authored funding intent. */
  giftCommitments?: import("../api/campaign-gift-commitment-api.ts").CampaignGiftCommitment[];
  benefitFundingV2?: Record<string, import("./preview-funding-model.ts").PreviewFundingPlanV2>;
  /** Monotonic per-campaign serial for stable funding row ids (never array position). */
  fundingRowSerial?: number;
  finalLimits?: import("./preview-model-final-preview.ts").PreviewFinalLimits;
  /** Explicit v2 limits authored by the owner form; absent = legacy projection. */
  limitsV2?: import("./preview-limits-model.ts").PreviewLimitsV2;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
  /** اختیاری در پیش‌نمایش؛ نبودش یعنی دامنهٔ پیش‌فرض (همهٔ فروشندگان، بدون استثنا). */
  scope?: PreviewCampaignScope;
  /** دامنهٔ شرط (چه کالاهایی صلاحیت دارند) مستقل از دامنهٔ سود. */
  qualifyingScope?: PreviewScopeDefinition;
  /** دامنهٔ دریافت‌کنندهٔ سود؛ فقط با ارجاع صریح می‌تواند همان دامنهٔ شرط باشد. */
  benefitScope?: PreviewScopeDefinition;
  /** منبع واحد هدف‌گیری مشتری در سطح کمپین؛ در پپیش‌نمایش صریح مقداردهی می‌شود. */
  targetCustomers?: PreviewCustomerTarget;
  /** Operational provenance: a fresh server draft versus a persisted contract record. */
  authoringSource?: "new" | "persisted";
  /** Server commercial name kept verbatim for display when no canonical translation exists. */
  contractName?: string;
  /** Persisted data that could not be read back losslessly; blocks lossy save/confirmation. */
  authoringBlockers?: { code: string; detail?: string }[];
};

/** List projection is not an editable campaign or a condition/scope snapshot. */
export type PreviewCampaignListRow = Pick<PreviewCampaign, "id" | "names" | "ownerSellerId" |
  "status" | "validFrom" | "validTo" | "qualifyingScope"> & {
  patternId?: string;
  contractName?: string;
  /** Same localized scalar the server searched, filtered and sorted. */
  listDisplayName?: string;
  limits: Pick<PreviewLimits, "budgetMinor">;
};

/**
 * Compatibility adapter for preview consumers that still read a rule-shaped view (simulation,
 * revision snapshot, read-only summaries). It always returns the campaign's single authoring unit;
 * there is no independent Rule state in the authoring model.
 */
export function previewCampaignRules(campaign: PreviewCampaign): PreviewRule[] {
  if (Array.isArray(campaign.rules)) {
    return campaign.rules.map((rule) => ({ id: rule.id, name: rule.name, condition: rule.condition, rewards: rule.rewards, itemScope: rule.itemScope }));
  }
  return [{ id: campaign.id, condition: campaign.condition, rewards: campaign.rewards }];
}

/** وضعیت انتشار همهٔ درخت‌های شرط قوانین کمپین. */
export function previewCampaignTreeIssues(campaign: PreviewCampaign): PreviewTreeIssue[] {
  return previewCampaignRules(campaign).flatMap((rule) => previewTreeIssues(rule.condition));
}

export function previewCampaignTreeIsValid(campaign: PreviewCampaign): boolean {
  return previewCampaignTreeIssues(campaign).length === 0;
}

/**
 * snapshot یک نسخهٔ انتشار: کپی عمیق و مستقل قوانین/شرط/پاداش‌ها.
 * ویرایش بعدی کمپین هرگز snapshot قبلی را تغییر نمی‌دهد (revision غیرقابل‌تغییر).
 */
export type PreviewRevisionSnapshot = {
  campaignId: string;
  version: number;
  rules: PreviewRule[];
  fingerprint: string;
};

export function previewRevisionSnapshot(campaign: PreviewCampaign): PreviewRevisionSnapshot {
  const rules: PreviewRule[] = previewCampaignRules(campaign).map((rule) => ({
    id: rule.id,
    condition: previewCloneCondition(rule.condition),
    rewards: rule.rewards.map((reward) => previewCloneReward(reward)),
    ...(rule.itemScope ? { itemScope: structuredClone(rule.itemScope) } : {}),
  }));
  return {
    campaignId: campaign.id,
    version: campaign.version,
    rules,
    fingerprint: JSON.stringify(rules),
  };
}

export function previewCloneFunding(split: PreviewFundingSplit): PreviewFundingSplit {
  return { platformBps: split.platformBps, sellerBps: split.sellerBps, partnerBps: split.partnerBps };
}

/** کپی کامل و مستقل یک پله؛ هیچ کران/سود/تکرار یا تأمینی گم نمی‌شود. */
export function previewCloneTier(tier: PreviewTierRow, id = tier.id): PreviewTierRow {
  return {
    id,
    minQuantity: tier.minQuantity,
    maxQuantity: tier.maxQuantity,
    minSubtotalMinor: tier.minSubtotalMinor,
    maxSubtotalMinor: tier.maxSubtotalMinor,
    includeMax: tier.includeMax,
    includeMin: tier.includeMin,
    repeatEvery: tier.repeatEvery,
    repeatCap: tier.repeatCap,
    percentageBps: tier.percentageBps,
    fixedAmountMinor: tier.fixedAmountMinor,
    benefits: tier.benefits?.map((benefit) => ({
      ...benefit,
      choices: benefit.choices ? [...benefit.choices] : undefined,
      funding: benefit.funding ? previewCloneFunding(benefit.funding) : undefined,
    })),
  };
}

function previewCloneLineSelector(selector: PreviewLineSelector): PreviewLineSelector {
  const excludeIds = selector.excludeIds ? [...selector.excludeIds] : undefined;
  if (selector.kind === "all") return { ...selector, excludeIds };
  if (selector.kind === "condition") return { ...selector, excludeIds, tree: previewCloneCondition(selector.tree) };
  return { ...selector, excludeIds, ids: [...selector.ids] };
}

export function previewCloneReward(reward: PreviewReward): PreviewReward {
  reward = structuredClone(reward);
  const funding = previewCloneFunding(reward.funding);
  switch (reward.kind) {
    case "line-percentage":
      return { ...reward, funding, target: previewCloneLineSelector(reward.target) };
    case "line-fixed":
      return { ...reward, funding, target: previewCloneLineSelector(reward.target) };
    case "line-target-price":
      return { ...reward, funding, target: previewCloneLineSelector(reward.target) };
    case "cart-fixed":
      return { ...reward, funding };
    case "cart-percentage":
      return { ...reward, funding };
    case "quantity-tier":
      return { ...reward, funding, target: previewCloneLineSelector(reward.target), tiers: reward.tiers.map((tier) => previewCloneTier(tier)) };
    case "spend-tier":
      return { ...reward, funding, tiers: reward.tiers.map((tier) => previewCloneTier(tier)) };
    case "nth-item":
      return { ...reward, funding, target: previewCloneLineSelector(reward.target) };
    case "gift-line":
      return {
        ...reward,
        funding,
        target: previewCloneLineSelector(reward.target),
        choices: reward.choices ? [...reward.choices] : undefined,
        components: reward.components ? reward.components.map((component) => ({ ...component })) : undefined,
      };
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
    return { ...node, value, ...(node.ownerCondition ? { ownerCondition: ownerConditionClone(node.ownerCondition) } : {}) };
  }
  return { ...node, children: node.children.map((child) => previewCloneCondition(child)) };
}

export function previewCloneScopeDefinition(definition: PreviewScopeDefinition): PreviewScopeDefinition {
  return {
    mode: definition.mode,
    selector: previewCloneLineSelector(definition.selector),
    exclusions: [...definition.exclusions],
    dynamic: definition.dynamic,
  };
}

export function previewCloneCampaign(campaign: PreviewCampaign): PreviewCampaign {
  campaign = structuredClone(campaign);
  return {
    ...campaign,
    names: { ...campaign.names },
    condition: previewCloneCondition(campaign.condition),
    rewards: campaign.rewards.map((reward) => previewCloneReward(reward)),
    limits: { ...campaign.limits },
    scope: campaign.scope
      ? {
          ...campaign.scope,
          sellerIds: [...campaign.scope.sellerIds],
          excludedOfferIds: [...campaign.scope.excludedOfferIds],
        }
      : undefined,
    qualifyingScope: campaign.qualifyingScope ? previewCloneScopeDefinition(campaign.qualifyingScope) : undefined,
    benefitScope: campaign.benefitScope ? previewCloneScopeDefinition(campaign.benefitScope) : undefined,
    targetCustomers: previewCloneCustomerTarget(campaign.targetCustomers ?? previewEmptyCustomerTarget()),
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
