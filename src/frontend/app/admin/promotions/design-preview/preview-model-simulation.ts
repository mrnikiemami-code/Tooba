/**
 * TOOBA-PROMOTION-P0 — شبیه‌سازی قطعی سبد، حل تعارض و ناوردای مالی.
 */
import { PREVIEW_NOW_ISO, PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import type { PreviewCampaign, PreviewRule } from "./preview-model-campaign.ts";
import { previewCampaignRules, previewLimitState, previewScopeLines } from "./preview-model-campaign.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import { previewCartFacts, previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import { previewEvaluateTree } from "./preview-model-eval.ts";
import type { PreviewFundedAmounts } from "./preview-model-money.ts";
import { PREVIEW_ZERO_FUNDING, previewAddFunding, previewAllocate } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewRewardContext, PreviewRewardKind, PreviewRewardOutcome } from "./preview-model-rewards.ts";
import { previewComputeReward, previewScaleAllocations } from "./preview-model-rewards.ts";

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
  unknownFields?: readonly PreviewFactField[];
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
  /** قوانینی که شرطشان درست شد؛ پاداش فقط از همین‌ها اعمال می‌شود. */
  matchedRules: PreviewRule[];
  context: PreviewRewardContext;
};

function previewInValidity(campaign: PreviewCampaign, nowIso: string): boolean {
  const now = Date.parse(nowIso);
  const from = Date.parse(campaign.validFrom);
  const to = Date.parse(campaign.validTo);
  if (!Number.isFinite(now) || !Number.isFinite(from) || !Number.isFinite(to)) return false;
  return now >= from && now <= to;
}

function previewRulesBenefit(rules: readonly PreviewRule[], context: PreviewRewardContext): { outcomes: PreviewRewardOutcome[]; benefitMinor: number } {
  const outcomes = rules.flatMap((rule) => rule.rewards.map((reward) => previewComputeReward(reward, context)));
  return { outcomes, benefitMinor: outcomes.reduce((sum, outcome) => sum + outcome.benefitMinor, 0) };
}

/**
 * شبیه‌سازی قطعی یک سبد در برابر کمپین‌های نمونه.
 *
 * ترتیب حل تعارض عیناً از kernel: (۱) رد نامناسب‌ها؛ (۲) تفکیک گروه انحصاری؛
 * (۳) BestOf داخل گروه؛ (۴) ترتیب priority desc و سپس id asc؛ (۵) اعمال با سقف/budget/floor.
 * هر تساوی حل‌نشده «fail closed» و بدون تخفیف ثبت می‌شود.
 */
export function previewSimulate({ campaigns, cart, couponCode, nowIso = PREVIEW_NOW_ISO, unknownFields = [] }: PreviewSimulationInput): PreviewSimulationResult {
  const facts = { ...previewCartFacts(cart, couponCode), unknownFields };
  const contextFor = (lines: PreviewCartFixture['lines']): PreviewRewardContext => {
    const scopedFacts = { ...previewCartFacts({ ...cart, lines }, couponCode), unknownFields };
    return { lines, cartSubtotalMinor: scopedFacts.cartSubtotalMinor, shippingCostMinor: cart.shippingCostMinor, facts: scopedFacts };
  };
  const rejected: PreviewRejection[] = [];
  const evidence: PreviewSimulationResult["evidence"] = [];
  const candidates: PreviewCandidate[] = [];

  for (const campaign of campaigns) {
    if (campaign.status !== "active") {
      rejected.push({ campaignId: campaign.id, reason: "not-active", detail: campaign.status });
      continue;
    }
    if ((campaign.currencyCode ?? PREVIEW_STORE_CURRENCY) !== PREVIEW_STORE_CURRENCY || unknownFields.includes("currency")) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "currency-mismatch-or-unknown" });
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
    if (campaign.claimPolicy === "code" && (unknownFields.includes("couponCode") || !campaign.couponCode?.trim() || campaign.couponCode.trim().toUpperCase() !== couponCode?.trim().toUpperCase())) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "coupon-required-or-unknown" });
      continue;
    }
    const scope = campaign.scope;
    const excluded = new Set(scope?.excludedOfferIds ?? []);
    const ownedLines = cart.lines.filter(line => !excluded.has(line.offerId) && (!campaign.ownerSellerId || campaign.ownerSellerId === line.sellerPartyId) && (!scope?.sellerScoped || scope.sellerIds.includes(line.sellerPartyId)));
    const qualifying = campaign.qualifyingScope ? previewScopeLines(campaign.qualifyingScope, ownedLines, facts) : ownedLines;
    const benefitLines = campaign.benefitScope ? previewScopeLines(campaign.benefitScope, ownedLines, facts) : ownedLines;
    if (qualifying.length === 0 || benefitLines.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "empty-scope" });
      continue;
    }
    const qualifyingFacts = contextFor(qualifying).facts;
    const context = contextFor(benefitLines);
    const rules = previewCampaignRules(campaign);
    const matchedRules: PreviewRule[] = [];
    for (const rule of rules) {
      const evaluation = previewEvaluateTree(rule.condition, qualifyingFacts);
      for (const item of evaluation.evidence) {
        evidence.push({ campaignId: campaign.id, nodeId: item.nodeId, field: item.field, matched: item.matched });
      }
      if (evaluation.matched) matchedRules.push(rule);
    }
    if (matchedRules.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: null });
      continue;
    }
    const { outcomes, benefitMinor } = previewRulesBenefit(matchedRules, context);
    if (benefitMinor <= 0) {
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: null });
      continue;
    }
    const primary = outcomes.filter((outcome) => outcome.benefitMinor > 0).sort((a, b) => b.benefitMinor - a.benefitMinor)[0]!;
    candidates.push({ campaign: campaign, outcome: primary, matchedRules, context });
  }

  const benefitOf = (candidate: PreviewCandidate): number =>
    previewRulesBenefit(candidate.matchedRules, candidate.context).benefitMinor;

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
    const matchedRewards = candidate.matchedRules.flatMap((rule) => rule.rewards);
    for (const reward of matchedRewards) {
      const outcome = previewComputeReward(reward, candidate.context);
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
          const line = cart.lines.find((item) => item.id === allocation.lineId);
          if (!line) return allocation;
          const allowed = Math.max(0, previewLineTotal(line) - Math.round((floor ?? 0) * line.quantity) - (lineDiscounts.get(line.id) ?? 0));
          if (allocation.amountMinor <= allowed) return allocation;
          notes.push("floor-applied");
          return { lineId: allocation.lineId, amountMinor: allowed };
        });
        benefit = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      }

      if (reward.kind === "shipping") benefit = Math.min(benefit, Math.max(0, cart.shippingCostMinor - shippingDiscount));
      if (benefit <= 0) {
        rejected.push({ campaignId: campaign.id, reason: benefit === 0 ? "min-price-floor" : "no-benefit", detail: reward.id });
        continue;
      }

      for (const allocation of allocations) {
        lineDiscounts.set(allocation.lineId, (lineDiscounts.get(allocation.lineId) ?? 0) + allocation.amountMinor);
      }
      if (reward.kind === "shipping") shippingDiscount += benefit;
      const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(benefit, [outcome.funding.platformMinor, outcome.funding.sellerMinor, outcome.funding.partnerMinor]);
      const funding = { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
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
