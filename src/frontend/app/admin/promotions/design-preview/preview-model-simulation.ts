/**
 * TOOBA-PROMOTION-P0 — شبیه‌سازی قطعی سبد، حل تعارض و ناوردای مالی.
 */
import { PREVIEW_NOW_ISO, PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import type { PreviewCampaign, PreviewRule } from "./preview-model-campaign.ts";
import { previewCampaignRules, previewLimitState, previewScopeLines } from "./preview-model-campaign.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import { previewCartFacts, previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import { previewEvaluateRuleTree, previewEvaluateTree } from "./preview-model-eval.ts";
import type { PreviewFundedAmounts } from "./preview-model-money.ts";
import { PREVIEW_ZERO_FUNDING, previewAddFunding, previewAllocate } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewReward, PreviewRewardContext, PreviewRewardKind, PreviewRewardOutcome } from "./preview-model-rewards.ts";
import { PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER, previewComputeReward, previewCreditIsVersioned, previewLoyaltyIsVersioned, previewScaleAllocations } from "./preview-model-rewards.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import { previewItemScopeIssues, previewItemScopeMatchesLine, previewRewardUsesItemScope, previewRuleItemBearing } from "./preview-model-item-scope.ts";
import { previewParticipationConsequence } from "./preview-model-participation.ts";
import type { PreviewFundingContext } from "./preview-funding-model.ts";
import { previewAttributeSellerMinor, previewCampaignFundingBlocker, previewFundingContextOf, previewRewardWithEffectiveFunding, previewSplitPartnerMinor } from "./preview-funding-model.ts";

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
  gifts?: import("./preview-tier-v2.ts").PreviewTierV2GiftAward[];
  giftItems?: import("./preview-model-rewards.ts").PreviewGiftAward[];
  giftChoice?: import("./preview-model-rewards.ts").PreviewGiftChoiceOutcome;
  giftRepeatSets?: number;
  funding: PreviewFundedAmounts;
  /** Per-partner share of the aggregate partner amount (largest-remainder, exact reconciliation). */
  partnerAttribution?: Array<{ partnerId: string; bps: number; amountMinor: number }>;
  /** False when the aggregate partner amount could not be split (invalid track); never silently dropped. */
  partnerFundingReconciled?: boolean;
  points: number | null;
  /** Versioned credit only: net eligible merchandise after final payable discounts. */
  creditBasisMinor?: number;
  /** Seller share attributed line by line to the actual selling party of each eligible line. */
  sellerAttribution?: Array<{ lineId: string; sellerId: string; amountMinor: number }>;
  /** False when the seller share could not be attributed per line (no authoritative line split). */
  sellerFundingReconciled?: boolean;
  evidence: string[];
};

export type PreviewSimulationInput = {
  campaigns: readonly PreviewCampaign[];
  cart: PreviewCartFixture;
  couponCode: string | null;
  nowIso?: string;
  unknownFields?: readonly PreviewFactField[];
  /** Preview context for participation admission; defaults to marketplace (platform) semantics. */
  edition?: PreviewEdition;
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
  entries: Array<{ rule: PreviewRule; context: PreviewRewardContext }>;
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
export function previewSimulate({ campaigns, cart, couponCode, nowIso = PREVIEW_NOW_ISO, unknownFields = [], edition = "marketplace-platform" }: PreviewSimulationInput): PreviewSimulationResult {
  const facts = { ...previewCartFacts(cart, couponCode), unknownFields };
  const shippingBaseMinor = Number.isFinite(cart.shippingCostMinor) && cart.shippingCostMinor >= 0 ? cart.shippingCostMinor : 0;
  const cartSellerIds = [...new Set(cart.lines.map((line) => line.sellerPartyId))];
  const contextFor = (lines: PreviewCartFixture['lines']): PreviewRewardContext => {
    const scopedFacts = { ...previewCartFacts({ ...cart, lines }, couponCode), unknownFields };
    return {
      lines,
      cartSubtotalMinor: scopedFacts.cartSubtotalMinor,
      shippingCostMinor: cart.shippingCostMinor,
      shippingSellerScope: { cartSellerIds, contextSellerIds: [...new Set(lines.map((line) => line.sellerPartyId))] },
      facts: scopedFacts,
    };
  };
  const rejected: PreviewRejection[] = [];
  const evidence: PreviewSimulationResult["evidence"] = [];
  const candidates: PreviewCandidate[] = [];
  /** One funding context per campaign; seller authorization is never inferred from ownership. */
  const fundingContextOf = (campaign: PreviewCampaign): PreviewFundingContext =>
    previewFundingContextOf(edition, campaign.ownerSellerId ?? null);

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
    if (campaign.claimPolicy === "code" && (unknownFields.includes("couponCode") || !campaign.couponCode?.trim() || campaign.couponCode.trim().toUpperCase() !== couponCode?.trim().toUpperCase())) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "coupon-required-or-unknown" });
      continue;
    }
    const scope = campaign.scope;
    const excluded = new Set(scope?.excludedOfferIds ?? []);
    const rules = previewCampaignRules(campaign);
    const versionedLoyaltyCampaign = rules.some((rule) => rule.rewards.some((reward) => previewLoyaltyIsVersioned(reward)));
    if (versionedLoyaltyCampaign && (campaign.limits.budgetMinor !== null
      || (campaign.finalLimits?.budgetMode === "limited" && campaign.finalLimits.budgetMinor != null)
      || campaign.finalLimits?.benefitAmountCapMinor != null)) {
      // A monetary budget/cap cannot bound point cost without an authoritative point valuation.
      rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: "loyalty-budget-valuation" });
      continue;
    }
    if (campaign.limits.budgetMinor !== null && campaign.limits.consumedMinor >= campaign.limits.budgetMinor) {
      rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: null });
      continue;
    }
    // An explicit v2 funding plan is a campaign precondition: if any benefit's effective plan is
    // not settled, nothing may be paid. This is not a "no benefit" result — it is a hard block.
    const fundingBlocker = previewCampaignFundingBlocker(campaign, fundingContextOf(campaign));
    if (fundingBlocker) {
      rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: fundingBlocker });
      continue;
    }
    const scopedModel = Array.isArray(campaign.rules);
    if (scopedModel && rules.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "no-rules" });
      continue;
    }
    const participation = scopedModel && edition !== "single-store" ? previewParticipationConsequence(campaign, edition) : null;
    let ownedLines = cart.lines.filter(line => !excluded.has(line.offerId) && (!campaign.ownerSellerId || campaign.ownerSellerId === line.sellerPartyId) && (!scope?.sellerScoped || scope.sellerIds.includes(line.sellerPartyId)));
    if (participation && participation.mode === "platform") {
      // Pending, no-response, declined and terms-changed sellers are excluded at activation.
      const admitted = new Set(participation.accepted);
      ownedLines = ownedLines.filter(line => admitted.has(line.sellerPartyId));
    }
    if (ownedLines.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: participation && participation.mode === "platform" ? "seller-not-admitted" : "empty-scope" });
      continue;
    }
    const qualifying = campaign.qualifyingScope ? previewScopeLines(campaign.qualifyingScope, ownedLines, facts) : ownedLines;
    const benefitLines = campaign.benefitScope ? previewScopeLines(campaign.benefitScope, ownedLines, facts) : ownedLines;
    if (qualifying.length === 0 || benefitLines.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "empty-scope" });
      continue;
    }
    const qualifyingFacts = contextFor(qualifying).facts;
    const legacyContext = contextFor(benefitLines);
    const entries: Array<{ rule: PreviewRule; context: PreviewRewardContext }> = [];
    const scopeCtx = { market: "IR", currency: PREVIEW_STORE_CURRENCY, authorizedSellerId: campaign.ownerSellerId ?? null };
    for (const rule of rules) {
      const ruleScope = rule.itemScope;
      if (scopedModel && ruleScope && previewRuleItemBearing(rule.rewards)) {
        const issues = previewItemScopeIssues(ruleScope, { rewards: rule.rewards }, { currency: PREVIEW_STORE_CURRENCY, ownerSellerId: campaign.ownerSellerId ?? null });
        if (issues.length > 0) {
          for (const code of issues) evidence.push({ campaignId: campaign.id, nodeId: `${rule.id}:scope:${code}`, field: "offerId", matched: false });
          continue;
        }
        if (ruleScope.mode === "direct" && (ruleScope.direct.serverSelection?.memberCount ?? 0) > 0) {
          // Server-owned membership is never fabricated in the sample cart.
          evidence.push({ campaignId: campaign.id, nodeId: `${rule.id}:scope:server-owned`, field: "offerId", matched: false });
          continue;
        }
        const scopeLines = benefitLines.filter((line) => previewItemScopeMatchesLine(ruleScope, line, scopeCtx));
        if (scopeLines.length === 0) {
          evidence.push({ campaignId: campaign.id, nodeId: `${rule.id}:scope:no-lines`, field: "offerId", matched: false });
          continue;
        }
        const ruleFacts = {
          ...contextFor(benefitLines).facts,
          scopeQuantity: scopeLines.reduce((sum, line) => sum + line.quantity, 0),
          scopeOfferIds: [...new Set(scopeLines.map(line => line.offerId))],
        };
        const evaluation = previewEvaluateRuleTree(rule.condition, ruleFacts);
        for (const item of evaluation.evidence) {
          evidence.push({ campaignId: campaign.id, nodeId: item.nodeId, field: item.field, matched: item.matched });
        }
        if (!evaluation.matched) continue;
        const scopedOfferIds = new Set(scopeLines.map((line) => line.offerId));
        const ruleContext: PreviewRewardContext = {
          ...contextFor(scopeLines),
          scopeOfferIds: scopedOfferIds,
          memberOfferIds: rule.rewards.some((reward) => reward.kind === "line-target-price") ? scopedOfferIds : undefined,
        };
        entries.push({ rule, context: ruleContext });
        continue;
      }
      const evaluation = scopedModel ? previewEvaluateRuleTree(rule.condition, qualifyingFacts) : previewEvaluateTree(rule.condition, qualifyingFacts);
      for (const item of evaluation.evidence) {
        evidence.push({ campaignId: campaign.id, nodeId: item.nodeId, field: item.field, matched: item.matched });
      }
      if (!evaluation.matched) continue;
      // Legacy rule without an explicit Items scope: keep the accepted campaign-level behavior unchanged.
      entries.push({ rule, context: legacyContext });
    }
    if (entries.length === 0) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: scopedModel ? "scope-not-satisfied" : null });
      continue;
    }
    const matchedRules = entries.map((entry) => entry.rule);
    const fundingContext = fundingContextOf(campaign);
    const effectiveOf = (reward: PreviewReward) => previewRewardWithEffectiveFunding(reward, campaign, fundingContext);
    const outcomes = entries.flatMap((entry) => entry.rule.rewards.map((reward) => previewComputeReward(effectiveOf(reward).reward, entry.context)));
    const benefitMinor = outcomes.reduce((sum, outcome) => sum + outcome.benefitMinor, 0);
    const hasAward = (outcome: import("./preview-model-rewards.ts").PreviewRewardOutcome) =>
      Boolean((outcome.gifts && outcome.gifts.length > 0) || (outcome.giftItems && outcome.giftItems.length > 0) || outcome.giftChoice?.status === "awarded")
      || (outcome.kind === "deferred-credit" && outcome.evidence.includes("credit-awaiting-net-basis"))
      || (outcome.kind === "loyalty-points" && outcome.evidence.includes("loyalty-awaiting-net-basis"));
    if (benefitMinor <= 0 && !outcomes.some(hasAward)) {
      for (const outcome of outcomes) {
        if (outcome.kind === "shipping" && outcome.evidence.includes(PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER)) {
          evidence.push({ campaignId: campaign.id, nodeId: `${outcome.rewardId}:shipping-quote-scope`, field: "shippingMethod", matched: false });
        }
      }
      rejected.push({
        campaignId: campaign.id,
        reason: "no-benefit",
        detail: outcomes.some((outcome) => outcome.evidence.includes(PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER))
          ? PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER
          : outcomes.some((outcome) => outcome.evidence.includes("credit-policy-invalid"))
            ? "credit-policy-invalid"
            : outcomes.some((outcome) => outcome.evidence.includes("loyalty-policy-invalid"))
              ? "loyalty-policy-invalid"
              : outcomes.some((outcome) => outcome.evidence.includes("loyalty-cofunding-valuation"))
                ? "loyalty-cofunding-valuation"
                : null,
      });
      continue;
    }
    const primary = outcomes.filter((outcome) => outcome.benefitMinor > 0 || outcome.points !== null).sort((a, b) => b.benefitMinor - a.benefitMinor)[0] ?? outcomes[0]!;
    candidates.push({ campaign: campaign, outcome: primary, matchedRules, entries, context: entries[0]!.context });
  }

  const benefitOf = (candidate: PreviewCandidate): number => {
    const fundingContext = fundingContextOf(candidate.campaign);
    return candidate.entries
      .flatMap((entry) => entry.rule.rewards.map((reward) => previewComputeReward(previewRewardWithEffectiveFunding(reward, candidate.campaign, fundingContext).reward, entry.context)))
      .reduce((sum, outcome) => sum + outcome.benefitMinor, 0);
  };
  const hasVersionedCredit = (candidate: PreviewCandidate): boolean =>
    candidate.entries.some((entry) => entry.rule.rewards.some((reward) => previewCreditIsVersioned(reward)));
  const hasVersionedLoyalty = (candidate: PreviewCandidate): boolean =>
    candidate.entries.some((entry) => entry.rule.rewards.some((reward) => previewLoyaltyIsVersioned(reward)));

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
      if (members.length > 1 && members.some(hasVersionedCredit)) {
        // Net credit depends on final direct discounts; never rank it against other rewards on gross value.
        for (const item of members) {
          rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: `${groupKey}:credit-net-basis` });
        }
        continue;
      }
      if (members.length > 1 && members.some(hasVersionedLoyalty)) {
        // Points have no monetary valuation; never let unknown-value points win or suppress a known reward.
        for (const item of members) {
          rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: `${groupKey}:loyalty-points-valuation` });
        }
        continue;
      }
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
      if (bestOf.length > 1 && bestOf.some(hasVersionedCredit)) {
        for (const item of bestOf) rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: "best-of:credit-net-basis" });
      } else if (bestOf.length > 1 && bestOf.some(hasVersionedLoyalty)) {
        for (const item of bestOf) rejected.push({ campaignId: item.campaign.id, reason: "conflict-fail-closed", detail: "best-of:loyalty-points-valuation" });
      } else {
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

  const pendingCredits: Array<{ campaign: PreviewCampaign; reward: PreviewReward; effective: import("./preview-funding-model.ts").PreviewEffectiveFunding; context: PreviewRewardContext }> = [];
  const pendingLoyalties: Array<{ campaign: PreviewCampaign; reward: PreviewReward; effective: import("./preview-funding-model.ts").PreviewEffectiveFunding; context: PreviewRewardContext }> = [];
  for (const candidate of ordered) {
    const campaign = candidate.campaign;
    let remainingBudget = budgetRemaining.get(campaign.id) ?? null;
    const fundingContext = fundingContextOf(campaign);
    const matchedRewards = candidate.entries.flatMap((entry) => entry.rule.rewards.map((authored) => {
      const { reward, effective } = previewRewardWithEffectiveFunding(authored, campaign, fundingContext);
      return { reward, effective, context: entry.context };
    }));
    for (const { reward, effective, context: rewardContext } of matchedRewards) {
      if (!effective.ok) {
        // An explicit v2 plan that is not settled blocks the money it would fund; it never defaults
        // to platform money. The precise reason is the first canonical funding issue.
        rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:${effective.issues[0]?.code ?? "invalid-funding"}` });
        continue;
      }
      if (previewCreditIsVersioned(reward)) {
        // Deferred until every direct merchandise discount has settled (order-independent net basis).
        pendingCredits.push({ campaign, reward, effective, context: rewardContext });
        continue;
      }
      if (previewLoyaltyIsVersioned(reward)) {
        // Points are evaluated after direct merchandise discounts settle; they never change payable or cash funding.
        pendingLoyalties.push({ campaign, reward, effective, context: rewardContext });
        continue;
      }
      const outcome = previewComputeReward(reward, rewardContext);
      const hasGiftOutcome = Boolean(
        (outcome.gifts && outcome.gifts.length > 0) || (outcome.giftItems && outcome.giftItems.length > 0) || outcome.giftChoice?.status === "awarded",
      );
      if (outcome.benefitMinor <= 0 && !hasGiftOutcome) {
        if (outcome.kind === "shipping" && outcome.evidence.includes(PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER)) {
          evidence.push({ campaignId: campaign.id, nodeId: `${reward.id}:shipping-quote-scope`, field: "shippingMethod", matched: false });
          rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:${PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER}` });
        }
        continue;
      }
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

      if (reward.kind === "shipping") benefit = Math.min(benefit, Math.max(0, shippingBaseMinor - shippingDiscount));
      if (benefit <= 0 && !hasGiftOutcome) {
        rejected.push({ campaignId: campaign.id, reason: benefit === 0 ? "min-price-floor" : "no-benefit", detail: reward.id });
        continue;
      }

      // Non-payable outcomes (gifts, legacy credit, loyalty, referral) never enter the merchandise discount ledger.
      if (outcome.affectsPayable) {
        for (const allocation of allocations) {
          lineDiscounts.set(allocation.lineId, (lineDiscounts.get(allocation.lineId) ?? 0) + allocation.amountMinor);
        }
      }
      if (reward.kind === "shipping") shippingDiscount += benefit;
      const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(benefit, [outcome.funding.platformMinor, outcome.funding.sellerMinor, outcome.funding.partnerMinor]);
      const funding = { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
      fundingTotal = previewAddFunding(fundingTotal, funding);
      benefitTotal += benefit;
      if (remainingBudget !== null) remainingBudget = Math.max(0, remainingBudget - benefit);
      // Seller money is attributed to the actual selling party of each eligible line; a reward
      // without a line split cannot reconcile a seller share and reports that explicitly.
      const sellerSplit = allocations.length > 0
        ? previewAttributeSellerMinor(allocations, (lineId) => cart.lines.find((line) => line.id === lineId)?.sellerPartyId ?? null, funding.sellerMinor)
        : null;
      // Partner money is split across the plan's named partners by their individual BPS using the
      // same deterministic largest-remainder allocation; the sum always reconciles to partnerMinor.
      const partnerSplit = effective.partners.length > 0
        ? previewSplitPartnerMinor(funding.partnerMinor, effective.partners)
        : null;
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
        ...(sellerSplit ? { sellerAttribution: sellerSplit.lines, sellerFundingReconciled: sellerSplit.reconciled } : {}),
        ...(partnerSplit ? { partnerAttribution: partnerSplit.rows, partnerFundingReconciled: partnerSplit.reconciled } : {}),
        ...(outcome.gifts ? { gifts: outcome.gifts } : {}),
        ...(outcome.giftItems ? { giftItems: outcome.giftItems } : {}),
        ...(outcome.giftChoice ? { giftChoice: outcome.giftChoice } : {}),
        ...(outcome.giftRepeatSets !== undefined ? { giftRepeatSets: outcome.giftRepeatSets } : {}),
        evidence: notes,
      });
    }
    budgetRemaining.set(campaign.id, remainingBudget);
  }

  // Versioned credit settles after all payable merchandise discounts and never changes the current payable amount.
  for (const pending of pendingCredits) {
    const { campaign, reward } = pending;
    let remainingBudget = budgetRemaining.get(campaign.id) ?? null;
    const outcome = previewComputeReward(reward, { ...pending.context, finalLineDiscountsMinor: lineDiscounts });
    if (outcome.benefitMinor <= 0) {
      const detail = outcome.evidence.includes("credit-zero-net") ? "credit-zero-net"
        : outcome.evidence.includes("credit-base-invalid") ? "credit-base-invalid"
          : outcome.evidence.includes("credit-policy-invalid") ? "credit-policy-invalid" : "no-benefit";
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:${detail}` });
      continue;
    }
    if (remainingBudget !== null && remainingBudget <= 0) {
      rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: reward.id });
      continue;
    }
    let benefit = outcome.benefitMinor;
    const notes = [...outcome.evidence];
    if (remainingBudget !== null && benefit > remainingBudget) {
      benefit = remainingBudget;
      notes.push("budget-partial");
    }
    const allocations = outcome.lineAllocations.length > 0 ? previewScaleAllocations(outcome.lineAllocations, benefit) : [];
    const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(benefit, [outcome.funding.platformMinor, outcome.funding.sellerMinor, outcome.funding.partnerMinor]);
    const funding = { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
    fundingTotal = previewAddFunding(fundingTotal, funding);
    benefitTotal += benefit;
    if (remainingBudget !== null) remainingBudget = Math.max(0, remainingBudget - benefit);
    budgetRemaining.set(campaign.id, remainingBudget);
    const sellerSplit = allocations.length > 0
      ? previewAttributeSellerMinor(allocations, (lineId) => cart.lines.find((line) => line.id === lineId)?.sellerPartyId ?? null, funding.sellerMinor)
      : null;
    const creditPartnerSplit = pending.effective.partners.length > 0
      ? previewSplitPartnerMinor(funding.partnerMinor, pending.effective.partners)
      : null;
    fired.push({
      campaignId: campaign.id,
      campaignVersion: campaign.version,
      rewardId: reward.id,
      kind: reward.kind,
      benefitMinor: benefit,
      payableBenefitMinor: 0,
      allocations,
      funding,
      points: outcome.points,
      ...(sellerSplit ? { sellerAttribution: sellerSplit.lines, sellerFundingReconciled: sellerSplit.reconciled } : {}),
      ...(creditPartnerSplit ? { partnerAttribution: creditPartnerSplit.rows, partnerFundingReconciled: creditPartnerSplit.reconciled } : {}),
      ...(outcome.creditBasisMinor !== undefined ? { creditBasisMinor: outcome.creditBasisMinor } : {}),
      evidence: notes,
    });
  }

  // Versioned loyalty points settle after all direct discounts; point-only awards carry zero monetary benefit/funding and preserve payable.
  for (const pending of pendingLoyalties) {
    const { campaign, reward } = pending;
    const outcome = previewComputeReward(reward, { ...pending.context, finalLineDiscountsMinor: lineDiscounts });
    if (outcome.points === null || outcome.points <= 0 || outcome.benefitMinor !== 0 || outcome.affectsPayable) {
      const detail = outcome.evidence.includes("loyalty-zero-net") ? "loyalty-zero-net"
        : outcome.evidence.includes("loyalty-below-increment") ? "loyalty-below-increment"
          : outcome.evidence.includes("loyalty-base-invalid") ? "loyalty-base-invalid"
            : outcome.evidence.includes("loyalty-policy-invalid") ? "loyalty-policy-invalid"
              : outcome.evidence.includes("loyalty-cofunding-valuation") ? "loyalty-cofunding-valuation"
                : outcome.evidence.includes("loyalty-overflow") ? "loyalty-overflow" : "no-benefit";
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:${detail}` });
      continue;
    }
    fired.push({
      campaignId: campaign.id,
      campaignVersion: campaign.version,
      rewardId: reward.id,
      kind: reward.kind,
      benefitMinor: 0,
      payableBenefitMinor: 0,
      allocations: [],
      funding: { ...PREVIEW_ZERO_FUNDING },
      points: outcome.points,
      evidence: [...outcome.evidence],
    });
  }

  const lineResults = cart.lines.map((line) => {
    const subtotalMinor = previewLineTotal(line);
    const discountMinor = Math.min(subtotalMinor, lineDiscounts.get(line.id) ?? 0);
    return { lineId: line.id, subtotalMinor, discountMinor, payableMinor: subtotalMinor - discountMinor };
  });
  const subtotal = lineResults.reduce((sum, line) => sum + line.subtotalMinor, 0);
  const lineDiscount = lineResults.reduce((sum, line) => sum + line.discountMinor, 0);
  const shippingDiscountMinor = Math.min(shippingDiscount, shippingBaseMinor);
  const payable = subtotal - lineDiscount + shippingBaseMinor - shippingDiscountMinor;

  const simulatedBudgetRemaining =
    campaigns.length === 1 ? budgetRemaining.get(campaigns[0]!.id) ?? null : null;

  return {
    cartId: cart.id,
    currency: PREVIEW_STORE_CURRENCY,
    lineResults,
    order: {
      subtotalMinor: subtotal,
      lineDiscountMinor: lineDiscount,
      shippingBaseMinor,
      shippingDiscountMinor,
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
  if (result.order.shippingDiscountMinor < 0 || result.order.shippingDiscountMinor > result.order.shippingBaseMinor) return false;
  if (result.order.payableMinor !== result.order.subtotalMinor - result.order.lineDiscountMinor + result.order.shippingBaseMinor - result.order.shippingDiscountMinor) return false;
  if (result.fired.some((reward) => reward.payableBenefitMinor < 0 || reward.payableBenefitMinor > reward.benefitMinor)) return false;
  // Per-partner attribution must reconcile exactly to the aggregate partner amount on every reward.
  if (result.fired.some((reward) => {
    if (!reward.partnerAttribution) return false;
    const sum = reward.partnerAttribution.reduce((total, row) => total + row.amountMinor, 0);
    return sum !== reward.funding.partnerMinor || reward.partnerFundingReconciled === false;
  })) return false;
  if (result.fired.some((reward) => reward.kind === "deferred-credit" && reward.payableBenefitMinor !== 0)) return false;
  if (result.fired.some((reward) => reward.kind === "loyalty-points" && reward.evidence.includes("loyalty-pending-program")
    && (reward.payableBenefitMinor !== 0 || reward.benefitMinor !== 0
      || reward.funding.platformMinor !== 0 || reward.funding.sellerMinor !== 0 || reward.funding.partnerMinor !== 0
      || reward.points === null || reward.points <= 0))) return false;
  return result.lineResults.every((line) => line.discountMinor <= line.subtotalMinor);
}

/** مجموع benefit قابل‌پرداخت برای نمایش «تخفیف سفارش» در سبد. */
export function previewPayableBenefit(result: PreviewSimulationResult): number {
  return result.fired.reduce((sum, reward) => sum + reward.payableBenefitMinor, 0);
}

/**
 * Exact per-party simulated money for one fired reward. Platform/seller are single buckets; each
 * named partner is itemized from `partnerAttribution` (largest-remainder, already reconciled to the
 * aggregate partner amount in the engine). A partner bucket that cannot be itemized is reported via
 * `reconciled=false` rather than silently merged, so the UI can show "unavailable", never a guess.
 */
export type PreviewFiredFundingByParty = {
  benefitMinor: number;
  platformMinor: number;
  sellerMinor: number;
  partnerMinor: number;
  partners: Array<{ partnerId: string; amountMinor: number }>;
  reconciled: boolean;
};

export function previewFiredFundingByParty(reward: PreviewFiredReward): PreviewFiredFundingByParty {
  const partners = reward.partnerAttribution?.map((row) => ({ partnerId: row.partnerId, amountMinor: row.amountMinor })) ?? [];
  const namedSum = partners.reduce((sum, row) => sum + row.amountMinor, 0);
  const reconciled = reward.partnerFundingReconciled !== false && namedSum === reward.funding.partnerMinor;
  return {
    benefitMinor: reward.benefitMinor,
    platformMinor: reward.funding.platformMinor,
    sellerMinor: reward.funding.sellerMinor,
    partnerMinor: reward.funding.partnerMinor,
    partners,
    reconciled,
  };
}

/** Aggregate per-party money across every fired reward; the sum equals `funding.benefitMinor`. */
export function previewSimulatedFundingByParty(result: PreviewSimulationResult): PreviewFiredFundingByParty {
  const partners = new Map<string, number>();
  let platformMinor = 0;
  let sellerMinor = 0;
  let partnerMinor = 0;
  let reconciled = true;
  for (const reward of result.fired) {
    const row = previewFiredFundingByParty(reward);
    platformMinor += row.platformMinor;
    sellerMinor += row.sellerMinor;
    partnerMinor += row.partnerMinor;
    if (!row.reconciled) reconciled = false;
    for (const partner of row.partners) partners.set(partner.partnerId, (partners.get(partner.partnerId) ?? 0) + partner.amountMinor);
  }
  const rows = [...partners.entries()].map(([partnerId, amountMinor]) => ({ partnerId, amountMinor }));
  const namedSum = rows.reduce((sum, row) => sum + row.amountMinor, 0);
  return {
    benefitMinor: result.funding.benefitMinor,
    platformMinor,
    sellerMinor,
    partnerMinor,
    partners: rows,
    reconciled: reconciled && namedSum === partnerMinor,
  };
}
