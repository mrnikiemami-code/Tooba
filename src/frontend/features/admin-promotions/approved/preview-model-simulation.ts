/**
 * TOOBA-PROMOTION-P0 — شبیه‌سازی قطعی سبد، حل تعارض و ناوردای مالی.
 */
import { PREVIEW_NOW_ISO, PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import type { PreviewCampaign, PreviewRule } from "./preview-model-campaign.ts";
import { previewCampaignRules, previewScopeLines } from "./preview-model-campaign.ts";
import { previewBudgetCapacity, previewExistingMoneyCap, previewLimitsV2Issues, previewResolveLimits } from "./preview-limits-model.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import { previewCartFacts, previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import { previewEvaluateRuleTree, previewEvaluateTree } from "./preview-model-eval.ts";
import type { PreviewFundedAmounts } from "./preview-model-money.ts";
import { PREVIEW_ZERO_FUNDING, previewAddFunding } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewReward, PreviewRewardContext, PreviewRewardKind, PreviewRewardOutcome } from "./preview-model-rewards.ts";
import { PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER, previewComputeReward, previewCreditIsVersioned, previewLoyaltyIsVersioned } from "./preview-model-rewards.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import { previewItemScopeIssues, previewItemScopeMatchesLine, previewRewardUsesItemScope, previewRuleItemBearing } from "./preview-model-item-scope.ts";
import { previewParticipationConsequence } from "./preview-model-participation.ts";
import type { PreviewFundingContext } from "./preview-funding-model.ts";
import { previewCampaignFundingBlocker, previewFundingContextOf, previewRewardWithEffectiveFunding } from "./preview-funding-model.ts";
import type { PreviewFunderRemaining } from "./preview-limits-model.ts";
import { previewCloneFunderRemaining, previewConsumeFunderRemaining, previewCustomerPeriodBucket, previewFunderCapacityCovers, previewInitialFunderRemaining } from "./preview-limits-model.ts";
import { previewFunderMaxBenefit, previewSettledShares } from "./preview-simulation-funder.ts";
import { previewSettleAward, previewSettlePoints, previewGiftAwardCost, previewSettleGiftObligation, type PreviewGiftObligation } from "./preview-simulation-settle.ts";
import type { PreviewFiredReward, PreviewRejection, PreviewSimulationInput, PreviewSimulationResult } from "./preview-simulation-types.ts";
export * from "./preview-simulation-types.ts";

type PreviewCandidate = {
  campaign: PreviewCampaign;
  outcome: PreviewRewardOutcome;
  /** قوانینی که شرطشان درست شد؛ پاداش فقط از همین‌ها اعمال می‌شود. */
  matchedRules: PreviewRule[];
  entries: Array<{ rule: PreviewRule; context: PreviewRewardContext }>;
  context: PreviewRewardContext;
};

/**
 * Versioned gift funded-cost gate. A gift is a protected/atomic outcome: grant the whole object/pack
 * or nothing. Enforcement is possible only when the complete funded cost is known (every row valued);
 * an unvalued/pending gift keeps its existing accepted path (fires as a pending authorization, zero
 * cost) and is gated for activation elsewhere — never silently re-rejected here. When the cost is
 * fully known and exceeds the remaining campaign budget, no grant is made. Legacy gifts are untouched.
 */
function previewInValidity(campaign: PreviewCampaign, nowIso: string): boolean {
  const now = Date.parse(nowIso);
  const from = Date.parse(campaign.validFrom);
  const to = Date.parse(campaign.validTo);
  if (!Number.isFinite(now) || !Number.isFinite(from) || !Number.isFinite(to)) return false;
  return now >= from && now <= to;
}

/**
 * شبیه‌سازی قطعی یک سبد در برابر کمپین‌های نمونه.
 *
 * ترتیب حل تعارض عیناً از kernel: (۱) رد نامناسب‌ها؛ (۲) تفکیک گروه انحصاری؛
 * (۳) BestOf داخل گروه؛ (۴) ترتیب priority desc و سپس id asc؛ (۵) اعمال با سقف/budget/floor.
 * هر تساوی حل‌نشده «fail closed» و بدون تخفیف ثبت می‌شود.
 */
export function previewSimulate({ campaigns, cart, couponCode, nowIso = PREVIEW_NOW_ISO, unknownFields = [], edition = "marketplace-platform", customerPeriodFacts }: PreviewSimulationInput): PreviewSimulationResult {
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
    previewFundingContextOf(edition, campaign.ownerSellerId ?? null, false, false);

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
    const resolved = previewResolveLimits(campaign);
    if (campaign.limitsV2 && previewLimitsV2Issues(campaign.limitsV2).length > 0) {
      rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: "invalid-limits" });
      continue;
    }
    if (resolved.maxOrders !== null && resolved.usedOrders >= resolved.maxOrders) {
      rejected.push({ campaignId: campaign.id, reason: "total-limit", detail: null });
      continue;
    }
    if (resolved.maxUsesPerCustomer !== null) {
      if (resolved.customerPeriod === "campaign") {
        if (resolved.usedByCustomer >= resolved.maxUsesPerCustomer) {
          rejected.push({ campaignId: campaign.id, reason: "customer-limit", detail: null });
          continue;
        }
      } else {
        // Daily/weekly/monthly counts require actual period-keyed facts for the campaign-calendar
        // bucket containing `nowIso`; a missing fact fails closed instead of inventing a zero.
        const bucket = previewCustomerPeriodBucket(campaign, resolved.customerPeriod, nowIso);
        const fact = bucket !== null ? customerPeriodFacts?.[campaign.id]?.[resolved.customerPeriod]?.[bucket] : undefined;
        if (bucket === null || typeof fact !== "number" || !Number.isSafeInteger(fact) || fact < 0) {
          rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: `customer-period-fact-unavailable:${resolved.customerPeriod}` });
          continue;
        }
        if (fact >= resolved.maxUsesPerCustomer) {
          rejected.push({ campaignId: campaign.id, reason: "customer-limit", detail: null });
          continue;
        }
      }
    }
    if (campaign.claimPolicy === "code" && (unknownFields.includes("couponCode") || !campaign.couponCode?.trim() || campaign.couponCode.trim().toUpperCase() !== couponCode?.trim().toUpperCase())) {
      rejected.push({ campaignId: campaign.id, reason: "condition-not-met", detail: "coupon-required-or-unknown" });
      continue;
    }
    const scope = campaign.scope;
    const excluded = new Set(scope?.excludedOfferIds ?? []);
    const rules = previewCampaignRules(campaign);
    const versionedLoyaltyCampaign = rules.some((rule) => rule.rewards.some((reward) => previewLoyaltyIsVersioned(reward)));
    if (versionedLoyaltyCampaign && (resolved.budgetMode === "limited"
      || resolved.maxMonetaryPerOrderMinor != null)) {
      // A monetary budget/cap cannot bound point cost without an authoritative point valuation.
      rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: "loyalty-budget-valuation" });
      continue;
    }
    const initialBudget = previewBudgetCapacity(resolved);
    if (initialBudget !== null && initialBudget <= 0) {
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
    const tierCaps = campaign.limitsV2?.tierCaps;
    const legacyContext = { ...contextFor(benefitLines), ...(tierCaps ? { tierCaps } : {}) };
    const entries: Array<{ rule: PreviewRule; context: PreviewRewardContext }> = [];
    const scopeCtx = { market: cart.market === "iran" ? "IR" : cart.market === "uae" ? "AE" : cart.market, currency: PREVIEW_STORE_CURRENCY, authorizedSellerId: campaign.ownerSellerId ?? null };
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
          ...(tierCaps ? { tierCaps } : {}),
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
    // Compare the actually grantable (cap/budget/funder-aware) benefit for every candidate, legacy
    // and v2 alike. One stackable campaign cannot re-enter the best-of comparison recursively.
    return previewSimulate({ campaigns: [{ ...candidate.campaign, stacking: "stackable" }],
      cart, couponCode, nowIso, unknownFields, edition, customerPeriodFacts }).funding.benefitMinor;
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
  // Budget capacity is derived from the authored v2 config (or legacy projection), never from the
  // old sample counters. Unknown/omitted stays null (unlimited), zero stays zero (no capacity).
  const limitsByCampaign = new Map<string, ReturnType<typeof previewResolveLimits>>(
    campaigns.map((campaign) => {
      const resolved = previewResolveLimits(campaign);
      return [campaign.id, resolved] as const;
    }),
  );
  const budgetRemaining = new Map<string, number | null>(
    campaigns.map((campaign) => [campaign.id, previewBudgetCapacity(limitsByCampaign.get(campaign.id)!)]),
  );

  // Authoritative remaining funder commitments per campaign (platform, seller default/override,
  // named partners). Derived only from the authored v2 funder limits; absent = no commitment cap.
  const funderRemaining = new Map<string, PreviewFunderRemaining>(
    campaigns.map((campaign) => [campaign.id, campaign.limitsV2
      ? previewInitialFunderRemaining(campaign.limitsV2)
      : { platform: null, seller: new Map(), sellerDefault: null, sellerUsed: new Map(), partner: new Map() }] as const),
  );
  const funderHasCaps = (campaignId: string): boolean => {
    const row = funderRemaining.get(campaignId);
    return Boolean(row) && (row!.platform !== null || row!.sellerDefault !== null || row!.seller.size > 0 || row!.partner.size > 0);
  };

  // General per-order monetary benefit cap (merchandise + shipping + cash-denominated credit).
  const monetaryRemainingByCampaign = new Map<string, number | null>(
    campaigns.map((campaign) => [campaign.id, limitsByCampaign.get(campaign.id)?.maxMonetaryPerOrderMinor ?? null]),
  );
  const isAtomicOutcome = (kind: PreviewRewardKind): boolean => kind === "line-target-price" || kind === "bundle-price";
  const benefitCapOf = (campaignId: string, reward: PreviewReward): number | null => {
    const caps = limitsByCampaign.get(campaignId)?.benefits ?? {};
    const explicit = caps[reward.id];
    if (explicit && explicit.unit === "money" && explicit.amount !== null) return explicit.amount;
    // Existing authored reward capMinor/creditCapMinor stays authoritative; the v2 entry never duplicates it.
    const existing = previewExistingMoneyCap(reward);
    return existing === undefined ? null : existing;
  };

  const pendingCredits: Array<{ campaign: PreviewCampaign; reward: PreviewReward; effective: import("./preview-funding-model.ts").PreviewEffectiveFunding; context: PreviewRewardContext }> = [];
  const pendingLoyalties: Array<{ campaign: PreviewCampaign; reward: PreviewReward; effective: import("./preview-funding-model.ts").PreviewEffectiveFunding; context: PreviewRewardContext }> = [];
  for (const candidate of ordered) {
    const campaign = candidate.campaign;
    let remainingBudget = budgetRemaining.get(campaign.id) ?? null;
    let orderMonetaryRemaining = monetaryRemainingByCampaign.get(campaign.id) ?? null;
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
      // Versioned unified gifts grant a whole object/pack or nothing. The actual authorized gift cost
      // is a real monetary obligation when a budget or provider cap exists: an unknown/partial
      // valuation fails closed there, while the preview-only path (no monetary valuation required)
      // keeps its pending semantic without inventing a free cost.
      const valuationRequired = remainingBudget !== null || funderHasCaps(campaign.id);
      const giftCost = previewGiftAwardCost({
        reward, outcome, split: effective.split,
        currency: campaign.currencyCode ?? PREVIEW_STORE_CURRENCY,
        valuationRequired,
      });
      if (giftCost.status === "blocked") {
        rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: `${reward.id}:${giftCost.reason}` });
        continue;
      }
      let giftObligation: PreviewGiftObligation | null = null;
      if (giftCost.status === "valued") {
        if (remainingBudget !== null && giftCost.costMinor > remainingBudget) {
          rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: `${reward.id}:gift-cost` });
          continue;
        }
        const obligation = previewSettleGiftObligation({
          costMinor: giftCost.costMinor, rows: giftCost.rows,
          fundingSplit: effective.split!, partners: effective.partners,
        });
        if (!obligation) {
          rejected.push({ campaignId: campaign.id, reason: "conflict-fail-closed", detail: `${reward.id}:gift-funding-attribution` });
          continue;
        }
        if (funderHasCaps(campaign.id) && !previewFunderCapacityCovers(
          funderRemaining.get(campaign.id)!, obligation.funding,
          obligation.sellerSplit?.lines ?? [], obligation.partnerSplit?.rows ?? [],
        )) {
          rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:gift-funder-cap` });
          continue;
        }
        giftObligation = obligation;
      }
      const giftCostMinor = giftObligation?.costMinor ?? 0;
      // Typed individual cap: an indivisible special-price/bundle grant cannot be trimmed into a
      // different offer, so it is granted whole or not at all.
      const perBenefit = benefitCapOf(campaign.id, reward);
      if (perBenefit !== null && benefit > perBenefit) {
        if (isAtomicOutcome(reward.kind)) {
          rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:cap-exceeded-atomic` });
          continue;
        }
        benefit = perBenefit;
        notes.push("benefit-cap-applied");
      }
      if (benefit > 0 && orderMonetaryRemaining !== null && orderMonetaryRemaining <= 0) {
        rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:order-monetary-cap` });
        continue;
      }
      if (orderMonetaryRemaining !== null && benefit > orderMonetaryRemaining) {
        if (isAtomicOutcome(reward.kind)) {
          rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:order-monetary-cap` });
          continue;
        }
        benefit = orderMonetaryRemaining;
        notes.push("order-monetary-partial");
      }
      if (remainingBudget !== null && remainingBudget <= 0) {
        rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: reward.id });
        break;
      }
      // The reward's gift cost is already reserved from the remaining budget; cash must fit the rest.
      const budgetAvailable = remainingBudget === null ? null : remainingBudget - giftCostMinor;
      if (budgetAvailable !== null && benefit > budgetAvailable) {
        if (isAtomicOutcome(reward.kind)) {
          rejected.push({ campaignId: campaign.id, reason: "budget-exhausted", detail: `${reward.id}:atomic` });
          continue;
        }
        benefit = Math.max(0, budgetAvailable);
        notes.push("budget-partial");
      }

      const shippingCap = reward.kind === "shipping" ? Math.max(0, shippingBaseMinor - shippingDiscount) : null;
      const settleOf = (amount: number) => previewSettleAward({
        benefit: Math.min(amount, shippingCap ?? amount),
        allocations: outcome.lineAllocations,
        affectsPayable: outcome.affectsPayable,
        fundingSplit: outcome.funding,
        partners: effective.partners,
        lines: cart.lines,
        lineDiscounts,
        minPriceFloorMinor: campaign.limits.minPriceFloorMinor,
      });
      // Funder obligations constrain the exact settled shares. A divisible outcome is trimmed to the
      // greatest amount that fits; a protected/atomic outcome is granted whole or not at all.
      let settled = settleOf(benefit);
      if (funderHasCaps(campaign.id)) {
        const remaining = funderRemaining.get(campaign.id)!;
        let remainingForCash = remaining;
        if (giftObligation) {
          // The gift obligation consumes provider capacity first; cash is capped against what remains.
          remainingForCash = previewCloneFunderRemaining(remaining);
          previewConsumeFunderRemaining(remainingForCash, giftObligation.funding,
            giftObligation.sellerSplit?.lines ?? [], giftObligation.partnerSplit?.rows ?? []);
        }
        if (settled.benefit > 0) {
          const capped = previewFunderMaxBenefit(remainingForCash, settled.benefit, settleOf);
          if (!capped) {
            rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:funder-cap` });
            continue;
          }
          if (isAtomicOutcome(reward.kind) && capped.benefit < settled.benefit) {
            rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:funder-cap-atomic` });
            continue;
          }
          if (capped.benefit < settled.benefit) notes.push("funder-cap-applied");
          settled = capped;
        }
      }
      const { allocations, funding, sellerSplit, partnerSplit } = settled;
      benefit = settled.benefit;
      if (settled.floorApplied) notes.push("floor-applied");

      if (benefit <= 0 && !hasGiftOutcome) {
        const capMiss = notes.some((note) => note === "benefit-cap-applied" || note === "order-monetary-partial" || note === "budget-partial" || note === "funder-cap-applied");
        rejected.push({ campaignId: campaign.id, reason: capMiss ? "no-benefit" : "min-price-floor", detail: reward.id });
        continue;
      }

      if (outcome.affectsPayable) {
        for (const allocation of allocations) {
          lineDiscounts.set(allocation.lineId, (lineDiscounts.get(allocation.lineId) ?? 0) + allocation.amountMinor);
        }
      }
      if (reward.kind === "shipping") shippingDiscount += benefit;
      fundingTotal = previewAddFunding(fundingTotal, funding);
      benefitTotal += benefit;
      if (remainingBudget !== null) {
        // A versioned gift's authorized funded cost is a real budget obligation even though it is
        // excluded from the cash-discount amount.
        remainingBudget = Math.max(0, remainingBudget - benefit - giftCostMinor);
      }
      if (orderMonetaryRemaining !== null) orderMonetaryRemaining = Math.max(0, orderMonetaryRemaining - benefit);
      if (funderHasCaps(campaign.id)) {
        // Consume exactly the settled shares so later awards see the reduced commitment; a gift's
        // provider obligation is consumed once, before the cash shares of the same reward.
        const remaining = funderRemaining.get(campaign.id)!;
        if (giftObligation) {
          previewConsumeFunderRemaining(remaining, giftObligation.funding,
            giftObligation.sellerSplit?.lines ?? [], giftObligation.partnerSplit?.rows ?? []);
        }
        const shares = previewSettledShares(settled);
        previewConsumeFunderRemaining(remaining, funding, shares.sellerShares, shares.partnerShares);
      }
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
        ...(giftObligation ? {
          giftCostMinor: giftObligation.costMinor,
          giftFunding: giftObligation.funding,
          ...(giftObligation.sellerSplit ? { giftSellerAttribution: giftObligation.sellerSplit.lines, giftSellerFundingReconciled: giftObligation.sellerSplit.reconciled } : {}),
          ...(giftObligation.partnerSplit ? { giftPartnerAttribution: giftObligation.partnerSplit.rows, giftPartnerFundingReconciled: giftObligation.partnerSplit.reconciled } : {}),
        } : {}),
        evidence: notes,
      });
    }
    budgetRemaining.set(campaign.id, remainingBudget);
    monetaryRemainingByCampaign.set(campaign.id, orderMonetaryRemaining);
  }

  // Versioned credit settles after all payable merchandise discounts and never changes the current payable amount.
  for (const pending of pendingCredits) {
    const { campaign, reward } = pending;
    let remainingBudget = budgetRemaining.get(campaign.id) ?? null;
    let orderMonetaryRemaining = monetaryRemainingByCampaign.get(campaign.id) ?? null;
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
    // Credit is divisible: trim to the greatest amount fitting the individual cap, per-order cap and
    // remaining budget. Credit is cash-denominated, so it also consumes per-order monetary capacity.
    const creditCap = benefitCapOf(campaign.id, reward);
    if (creditCap !== null && benefit > creditCap) {
      benefit = creditCap;
      notes.push("benefit-cap-applied");
    }
    if (orderMonetaryRemaining !== null && benefit > orderMonetaryRemaining) {
      benefit = orderMonetaryRemaining;
      notes.push("order-monetary-partial");
    }
    if (remainingBudget !== null && benefit > remainingBudget) {
      benefit = remainingBudget;
      notes.push("budget-partial");
    }
    if (benefit <= 0) {
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:credit-capped` });
      continue;
    }
    const settleCredit = (amount: number) => previewSettleAward({
      benefit: amount,
      allocations: outcome.lineAllocations,
      affectsPayable: false,
      fundingSplit: outcome.funding,
      partners: pending.effective.partners,
      lines: cart.lines,
      lineDiscounts,
      minPriceFloorMinor: null,
    });
    let creditSettled = settleCredit(benefit);
    if (funderHasCaps(campaign.id)) {
      const capped = previewFunderMaxBenefit(funderRemaining.get(campaign.id)!, creditSettled.benefit, settleCredit);
      if (!capped) {
        rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:funder-cap` });
        continue;
      }
      if (capped.benefit < creditSettled.benefit) notes.push("funder-cap-applied");
      creditSettled = capped;
    }
    const { allocations, funding, sellerSplit } = creditSettled;
    const creditPartnerSplit = creditSettled.partnerSplit;
    benefit = creditSettled.benefit;
    fundingTotal = previewAddFunding(fundingTotal, funding);
    benefitTotal += benefit;
    if (remainingBudget !== null) remainingBudget = Math.max(0, remainingBudget - benefit);
    budgetRemaining.set(campaign.id, remainingBudget);
    if (orderMonetaryRemaining !== null) orderMonetaryRemaining = Math.max(0, orderMonetaryRemaining - benefit);
    monetaryRemainingByCampaign.set(campaign.id, orderMonetaryRemaining);
    if (funderHasCaps(campaign.id)) {
      const shares = previewSettledShares(creditSettled);
      previewConsumeFunderRemaining(funderRemaining.get(campaign.id)!, funding, shares.sellerShares, shares.partnerShares);
    }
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
    // Point cap is applied AFTER the existing fixed/increment computation; points never touch money.
    const pointCap = limitsByCampaign.get(campaign.id)?.benefits[reward.id];
    const settled = previewSettlePoints(outcome.points, pointCap, outcome.evidence);
    if (settled.points <= 0) {
      rejected.push({ campaignId: campaign.id, reason: "no-benefit", detail: `${reward.id}:points-cap-zero` });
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
      points: settled.points,
      evidence: settled.notes,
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

export { previewSimulationIsConsistent } from "./preview-simulation-consistency.ts";

/** مجموع benefit قابل‌پرداخت برای نمایش «تخفیف سفارش» در سبد. */
export function previewPayableBenefit(result: PreviewSimulationResult): number {
  return result.fired.reduce((sum, reward) => sum + reward.payableBenefitMinor, 0);
}

/** Per-party projection lives in preview-simulation-party.ts; re-exported for one import path. */
export type { PreviewFiredFundingByParty } from "./preview-simulation-party.ts";
export { previewFiredFundingByParty, previewSimulatedFundingByParty } from "./preview-simulation-party.ts";
