/**
 * TOOBA-PROMOTION-P0 — مجموعهٔ reward، خانوادهٔ سود، شکل هدیه و محاسبهٔ ناب reward.
 */
import type { PreviewCartLine } from "./preview-model-cart.ts";
import { previewCartLineProductId, previewLineTotal, previewSelectLines } from "./preview-model-cart.ts";
import {
  previewFixedCombinationRepetitions,
  previewFixedLegacyAggregate,
  previewFixedMode,
  previewPurchasedUnitsByProduct,
} from "./preview-fixed-combination.ts";
import type { PreviewFundedAmounts, PreviewFundingSplit } from "./preview-model-money.ts";
import { PREVIEW_ZERO_FUNDING, previewAddFunding, previewAllocate, previewApplyRate, previewFundingIsValid, previewFundingMode, previewSplitFunding } from "./preview-model-money.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import {
  previewMarginalMoneyMinor,
  previewRepeatMultiplier,
  previewTierForQuantity,
  previewTierForSpend,
  previewTierMoneyMinor,
  previewTierBenefits,
  previewTierOverlaps,
} from "./preview-model-tiers.ts";
import { previewBundleSpecialPriceOutcome, previewUnitSpecialPriceOutcome } from "./preview-model-set-price.ts";
import { previewEvaluateTierV2, previewTierIsV2 } from "./preview-tier-v2.ts";
import {
  PREVIEW_GIFT_HARNESS_LABEL,
  previewCustomerGiftChoice,
  previewCustomerGiftChoiceAvailableKeys,
  previewGiftIsV2,
  previewGiftRepeatMultiplier,
  previewGiftV2Issues,
} from "./preview-gift-candidates.ts";
import type { PreviewGiftItem } from "./preview-gift-candidates.ts";

import { previewGiftMode, previewRewardAffectsPayable, PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER } from "./preview-model-reward-definition.ts";
import type { PreviewReward, PreviewLineAllocation, PreviewGiftAward, PreviewGiftChoiceOutcome, PreviewRewardOutcome, PreviewRewardContext } from "./preview-model-reward-definition.ts";
export * from "./preview-model-reward-definition.ts";

/** New versioned next-purchase credit authoring; legacy records (no creditVersion) keep their historical behaviour. */
export function previewCreditIsVersioned(reward: PreviewReward): boolean {
  return reward.kind === "deferred-credit" && reward.design?.creditVersion === 2;
}

/** New versioned loyalty points authoring; legacy records keep their historical evaluator. */
export function previewLoyaltyIsVersioned(reward: PreviewReward): boolean {
  return reward.kind === "loyalty-points" && reward.design?.loyaltyVersion === 2;
}

/** Shared pure net eligible merchandise basis: gross line total minus actual direct merchandise discounts. */
function previewNetEligibleMerchandise(
  lines: readonly PreviewCartLine[],
  discounts: ReadonlyMap<string, number>,
): { ok: true; netBase: number; netByLine: Map<string, number> } | { ok: false } {
  const netByLine = new Map<string, number>();
  let netBase = 0;
  for (const line of lines) {
    const gross = previewLineTotal(line);
    const discount = discounts.get(line.id) ?? 0;
    if (!Number.isSafeInteger(gross) || gross < 0 || !Number.isFinite(discount) || discount < 0) return { ok: false };
    const net = gross - Math.min(gross, discount);
    netByLine.set(line.id, net);
    netBase += net;
  }
  if (!Number.isSafeInteger(netBase) || netBase < 0) return { ok: false };
  return { ok: true, netBase, netByLine };
}

export function previewScaleAllocations(allocations: PreviewLineAllocation[], targetMinor: number): PreviewLineAllocation[] {
  const total = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
  if (total === targetMinor) return allocations;
  const parts = previewAllocate(targetMinor, allocations.map((item) => item.amountMinor));
  return allocations.map((item, index) => ({ lineId: item.lineId, amountMinor: parts[index] ?? 0 }));
}

function previewAllocateOverLines(amountMinor: number, lines: readonly PreviewCartLine[]): PreviewLineAllocation[] {
  const parts = previewAllocate(amountMinor, lines.map((line) => previewLineTotal(line)));
  return lines.map((line, index) => ({ lineId: line.id, amountMinor: parts[index] ?? 0 }));
}

function previewAllocateOverNet(amountMinor: number, lines: readonly PreviewCartLine[], netByLine: ReadonlyMap<string, number>): PreviewLineAllocation[] {
  const parts = previewAllocate(amountMinor, lines.map((line) => Math.max(0, netByLine.get(line.id) ?? 0)));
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
  let gifts: import("./preview-tier-v2.ts").PreviewTierV2GiftAward[] = [];
  let giftItems: PreviewGiftAward[] = [];
  let giftChoice: PreviewGiftChoiceOutcome | undefined;
  let giftRepeatSets: number | undefined;
  let tierFunding: PreviewFundedAmounts | undefined;
  let creditBasisMinor: number | undefined;
  if (!previewFundingIsValid(reward.funding)) return { ...base, benefitMinor: 0, lineAllocations: [], funding: { ...PREVIEW_ZERO_FUNDING }, evidence: ["invalid-funding"] };
  const fundTiers = (tiers: readonly PreviewTierRow[], basis: "quantity" | "subtotal", value: number, unit: number, selected: PreviewTierRow, subtotal: number, repeats: number) => {
    const parts: { amount: number; funding: PreviewFundingSplit }[] = [];
    for (const tier of reward.kind === "quantity-tier" || reward.kind === "spend-tier" ? (reward.mode === "marginal" ? tiers : [selected]) : []) {
      for (const benefit of previewTierBenefits(tier)) {
        if (benefit.kind !== "percentage" && benefit.kind !== "fixed") continue;
        const row = { ...tier, benefits: [benefit] };
        const amount = reward.kind === "quantity-tier" || reward.kind === "spend-tier" ? (reward.mode === "marginal" ? previewMarginalMoneyMinor([row], basis, value, unit) : previewTierMoneyMinor(row, subtotal) * repeats) : 0;
        const funding = benefit.funding ?? reward.funding;
        if (!previewFundingIsValid(funding)) return undefined;
        parts.push({ amount, funding });
      }
    }
    const amounts = previewAllocate(benefitMinor, parts.map(part => part.amount));
    return parts.reduce((total, part, index) => previewAddFunding(total, previewSplitFunding(amounts[index] ?? 0, part.funding)), { ...PREVIEW_ZERO_FUNDING });
  };

  switch (reward.kind) {
    case "line-percentage": {
      const lines = context.scopeOfferIds
        ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId))
        : previewSelectLines(reward.target, context.lines, context.facts);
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
      if (context.scopeOfferIds) {
        const lines = context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId));
        if (lines.length === 0) { evidence.push("no-target-lines"); break; }
        const fixedMode = previewFixedMode(reward.design?.fixedMode, reward.design?.amountBasis);
        const legacyAggregate = previewFixedLegacyAggregate(reward.design);
        if (fixedMode === "per-unit" && !legacyAggregate) {
          allocations = lines.map((line) => ({ lineId: line.id, amountMinor: Math.min(previewLineTotal(line), reward.amountMinor * line.quantity) }));
          benefitMinor = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
        } else if (fixedMode === "combination" && !legacyAggregate) {
          // Only units actually consumed by complete combinations are discounted; extra eligible units are never
          // allocated a discount. Mixed-seller or non-integer-unit contexts fail closed (no invented policy).
          const sellers = new Set(lines.map((line) => line.sellerPartyId));
          const unitsSupported = lines.every((line) => Number.isSafeInteger(line.quantity) && line.quantity > 0);
          const rows = reward.design?.combinationQuantities;
          if (sellers.size > 1) {
            evidence.push("fixed-combination:unsupported-mixed-seller");
          } else if (!unitsSupported) {
            evidence.push("fixed-combination:unsupported-mixed-unit");
          } else {
            const purchased = previewPurchasedUnitsByProduct(lines, previewCartLineProductId);
            const rawRepetitions = previewFixedCombinationRepetitions(rows, purchased);
            const cap = reward.design?.repeatCap;
            const times = cap != null ? (Number.isSafeInteger(cap) && cap > 0 ? Math.min(rawRepetitions, cap) : 0) : rawRepetitions;
            const remaining = new Map<string, number>();
            for (const row of rows ?? []) {
              if (row && row.productId && typeof row.quantity === "number" && Number.isSafeInteger(row.quantity) && row.quantity > 0) {
                remaining.set(row.productId, row.quantity * times);
              }
            }
            const consumedAllocations: PreviewLineAllocation[] = [];
            const consumedAmounts: number[] = [];
            for (const line of lines) {
              const productId = previewCartLineProductId(line.offerId);
              const need = remaining.get(productId) ?? 0;
              if (need <= 0) continue;
              const units = Math.min(need, line.quantity);
              remaining.set(productId, need - units);
              if (units <= 0) continue;
              const amount = Math.round(line.unitPriceMinor * units);
              if (amount <= 0) continue;
              consumedAllocations.push({ lineId: line.id, amountMinor: amount });
              consumedAmounts.push(amount);
            }
            const consumedSubtotal = consumedAmounts.reduce((sum, value) => sum + value, 0);
            const requested = reward.amountMinor * times;
            benefitMinor = times > 0 ? Math.min(consumedSubtotal, requested) : 0;
            const parts = benefitMinor > 0 && consumedSubtotal > 0 ? previewAllocate(benefitMinor, consumedAmounts) : [];
            allocations = consumedAllocations.map((entry, index) => ({ lineId: entry.lineId, amountMinor: parts[index] ?? 0 }));
            evidence.push(`fixed-combination:${times}`);
          }
        } else {
          // Historical aggregate repeat computation is preserved for legacy read behaviour only; new
          // authoring validates it as needing explicit repair instead of translating the scalar step.
          const eligibleMinor = lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
          const step = reward.design?.repeatStep;
          const quantity = lines.reduce((sum, line) => sum + line.quantity, 0);
          const repeated = reward.design?.repeatEnabled === true;
          const cap = reward.design?.repeatCap;
          const repetitions = !repeated ? 1 : typeof step === "number" && Number.isSafeInteger(step) && step > 0 && Number.isSafeInteger(quantity) && quantity >= 0 ? Math.floor(quantity / step) : 0;
          const times = repeated && cap != null ? (Number.isSafeInteger(cap) && cap > 0 ? Math.min(repetitions, cap) : 0) : repetitions;
          benefitMinor = Math.min(eligibleMinor, reward.amountMinor * times);
          if (repeated) evidence.push(`fixed-repeat:${times}`);
          allocations = previewAllocateOverLines(benefitMinor, lines);
        }
        if (reward.capMinor !== null && reward.capMinor !== undefined && benefitMinor > reward.capMinor) {
          benefitMinor = reward.capMinor;
          allocations = previewScaleAllocations(allocations, benefitMinor);
          evidence.push("cap-applied");
        }
        evidence.push("scope-targets");
        break;
      }
      const lines = previewSelectLines(reward.target, context.lines, context.facts);
      allocations = lines.map((line) => ({ lineId: line.id, amountMinor: Math.min(reward.amountMinor, previewLineTotal(line)) }));
      benefitMinor = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
      if (reward.capMinor !== null && reward.capMinor !== undefined && benefitMinor > reward.capMinor) {
        benefitMinor = reward.capMinor;
        allocations = previewScaleAllocations(allocations, benefitMinor);
        evidence.push("cap-applied");
      }
      if (lines.length === 0) evidence.push("no-target-lines");
      break;
    }
    case "line-target-price": {
      const outcome = previewUnitSpecialPriceOutcome(reward, context.lines, context.memberOfferIds);
      allocations = outcome.allocations;
      benefitMinor = outcome.amountMinor;
      evidence.push(...outcome.evidence);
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
      if (previewTierIsV2(reward)) {
        const scoped = context.scopeOfferIds ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId)) : context.lines;
        const eligibleSubtotal = scoped.reduce((sum, line) => sum + previewLineTotal(line), 0);
        const eligibleQuantity = scoped.reduce((sum, line) => sum + line.quantity, 0);
        const outcome = previewEvaluateTierV2(reward, eligibleQuantity, eligibleSubtotal, eligibleQuantity, {
          giftContractAvailable: context.giftContractAvailable === true,
          tierCaps: context.tierCaps?.[reward.id],
        });
        benefitMinor = outcome.benefitMinor;
        gifts = outcome.gifts;
        allocations = previewAllocateOverLines(benefitMinor, scoped);
        evidence.push(...outcome.evidence, "scope-targets");
        break;
      }
      if (reward.tiers.some((tier,index) => reward.tiers.slice(index+1).some(other => previewTierOverlaps(tier, other, "quantity")))) { evidence.push("tier-overlap"); break; }
      const lines = context.scopeOfferIds
        ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId))
        : previewSelectLines(reward.target, context.lines, context.facts);
      const quantity = lines.reduce((sum, line) => sum + line.quantity, 0);
      const tier = previewTierForQuantity(reward.tiers, quantity);
      if (!tier) {
        evidence.push("no-tier");
        break;
      }
      const subtotal = lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
      if (reward.mode === "marginal") {
        benefitMinor = previewMarginalMoneyMinor(reward.tiers, "quantity", quantity, lines.length > 0 ? subtotal / Math.max(1e-9, quantity) : 0);
        evidence.push("tier-mode:marginal");
      } else {
        const repeats = previewRepeatMultiplier(reward.repeatEvery, reward.repeatCap, quantity);
        benefitMinor = previewTierMoneyMinor(tier, subtotal) * repeats;
        if (repeats > 1) evidence.push(`tier-repeat:${repeats}`);
      }
      benefitMinor = Math.min(benefitMinor, subtotal);
      tierFunding = fundTiers(reward.tiers, "quantity", quantity, subtotal / Math.max(1e-9, quantity), tier, subtotal, previewRepeatMultiplier(reward.repeatEvery, reward.repeatCap, quantity));
      if (!tierFunding) { benefitMinor = 0; evidence.push("invalid-funding"); }
      allocations = previewAllocateOverLines(benefitMinor, lines);
      evidence.push(`tier:${tier.id}`);
      break;
    }
    case "spend-tier": {
      if (previewTierIsV2(reward)) {
        const scoped = context.scopeOfferIds ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId)) : context.lines;
        const eligibleSubtotal = scoped.reduce((sum, line) => sum + previewLineTotal(line), 0);
        const eligibleQuantity = scoped.reduce((sum, line) => sum + line.quantity, 0);
        const outcome = previewEvaluateTierV2(reward, eligibleSubtotal, eligibleSubtotal, eligibleQuantity, {
          giftContractAvailable: context.giftContractAvailable === true,
          tierCaps: context.tierCaps?.[reward.id],
        });
        benefitMinor = outcome.benefitMinor;
        gifts = outcome.gifts;
        allocations = previewAllocateOverLines(benefitMinor, scoped);
        evidence.push(...outcome.evidence, "scope-targets");
        break;
      }
      if (reward.tiers.some((tier,index) => reward.tiers.slice(index+1).some(other => previewTierOverlaps(tier, other, "subtotal")))) { evidence.push("tier-overlap"); break; }
      const tier = previewTierForSpend(reward.tiers, context.cartSubtotalMinor);
      if (!tier) {
        evidence.push("no-tier");
        break;
      }
      if (reward.mode === "marginal") {
        benefitMinor = previewMarginalMoneyMinor(reward.tiers, "subtotal", context.cartSubtotalMinor, 0);
        evidence.push("tier-mode:marginal");
      } else {
        const repeats = previewRepeatMultiplier(reward.repeatEvery, reward.repeatCap, context.cartSubtotalMinor);
        benefitMinor = previewTierMoneyMinor(tier, context.cartSubtotalMinor) * repeats;
        if (repeats > 1) evidence.push(`tier-repeat:${repeats}`);
      }
      benefitMinor = Math.min(benefitMinor, context.cartSubtotalMinor);
      tierFunding = fundTiers(reward.tiers, "subtotal", context.cartSubtotalMinor, 0, tier, context.cartSubtotalMinor, previewRepeatMultiplier(reward.repeatEvery, reward.repeatCap, context.cartSubtotalMinor));
      if (!tierFunding) { benefitMinor = 0; evidence.push("invalid-funding"); }
      allocations = previewAllocateOverLines(benefitMinor, context.lines);
      evidence.push(`tier:${tier.id}`);
      break;
    }
    case "nth-item": {
      const lines = previewSelectLines(reward.target, context.lines, context.facts);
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
      if (previewGiftIsV2(reward.design)) {
        const mode = previewGiftMode(reward) ?? "different";
        const fixtureAllowed = context.giftFixtureAllowed === true;
        const contractAvailable = context.giftContractAvailable === true;
        const items = Array.isArray(reward.design?.giftItems) ? reward.design.giftItems : [];
        const validation = previewGiftV2Issues({
          giftMode: mode,
          items,
          chooseCount: reward.chooseCount,
          repeatEnabled: reward.design?.repeatEnabled,
          repeatStep: reward.design?.repeatStep,
          repeatCap: reward.design?.repeatCap,
          fixtureAllowed,
        });
        if (validation.length > 0) {
          const code = validation[0]!.code;
          evidence.push("gift-invalid:" + code);
          if (mode === "choice") {
            giftChoice = { status: "rejected", selectedKey: context.giftSelectedKeys?.[0] ?? null, code, availableKeys: [], evidence: ["gift-invalid:" + code] };
          }
          break;
        }
        if (mode === "choice") {
          if (!contractAvailable) {
            const pendingEvidence = ["gift-contract-pending"];
            giftChoice = {
              status: "pending",
              selectedKey: context.giftSelectedKeys?.[0] ?? null,
              code: "BLOCKED_GIFT_OFFER_CONTRACT",
              availableKeys: [],
              evidence: pendingEvidence,
            };
            evidence.push(...pendingEvidence, "gift-choice", "gift-value-excluded-from-cash-discount");
            break;
          }
          const selectedKeys = context.giftSelectedKeys ?? [];
          const currentCandidates = context.giftCurrentCandidates ?? [];
          const result = previewCustomerGiftChoice(items, currentCandidates, selectedKeys, { contractAvailable: true, fixtureAllowed });
          if (result.status === "awarded") {
            const award: PreviewGiftAward = {
              key: result.key,
              kind: result.kind,
              ...(result.offerId ? { offerId: result.offerId } : {}),
              ...(result.bundleId ? { bundleId: result.bundleId } : {}),
              ...(result.bundleRevision !== undefined ? { bundleRevision: result.bundleRevision } : {}),
              quantity: 1,
              productTitle: result.item.productTitle,
              variantLabel: result.item.variantLabel ?? null,
              sellerId: result.item.sellerId,
              sellerName: result.item.sellerName,
              authorization: "authorized",
              ...(result.provenance ? { provenance: { ...result.provenance } } : {}),
              ...(result.fixtureLabel ? { fixtureLabel: result.fixtureLabel } : {}),
            };
            giftChoice = {
              status: "awarded",
              selectedKey: result.key,
              code: null,
              availableKeys: previewCustomerGiftChoiceAvailableKeys(items, currentCandidates),
              award,
              awardQuantity: 1,
              completeBundle: result.completeBundle,
              evidence: result.evidence,
            };
            evidence.push(...result.evidence);
          } else {
            giftChoice = {
              status: "rejected",
              selectedKey: selectedKeys[0] ?? null,
              code: result.code,
              availableKeys: result.availableKeys,
              evidence: result.evidence,
            };
            evidence.push(...result.evidence);
          }
          evidence.push("gift-choice", "gift-value-excluded-from-cash-discount");
          break;
        }
        const scopeLines = context.scopeOfferIds
          ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId))
          : previewSelectLines(reward.target, context.lines, context.facts);
        const eligibleLines = scopeLines.filter((line) => typeof line.quantity === "number" && Number.isFinite(line.quantity) && line.quantity > 0);
        const eligibleQuantity = eligibleLines.reduce((sum, line) => sum + line.quantity, 0);
        if (!(eligibleQuantity > 0)) {
          evidence.push("gift-no-eligible-items");
          break;
        }
        const repeat = previewGiftRepeatMultiplier({
          eligibleQuantity,
          repeatEnabled: reward.design?.repeatEnabled === true,
          repeatStep: reward.design?.repeatStep ?? null,
          repeatCap: reward.design?.repeatCap ?? null,
        });
        if (!repeat.ok) {
          evidence.push("gift-invalid:" + repeat.code);
          break;
        }
        if (repeat.multiplier <= 0) {
          evidence.push("gift-repeat-no-completed-interval", "gift-repeat-sets:0");
          break;
        }
        const authorization: PreviewGiftAward["authorization"] = contractAvailable ? "authorized" : "pending";
        const hasFixture = items.some((item) => item.fixtureLabel !== undefined);
        if (!contractAvailable) evidence.push("gift-contract-pending");
        const scaleQuantity = (item: PreviewGiftItem): number => {
          const precision = typeof item.quantityPrecision === "number" && Number.isSafeInteger(item.quantityPrecision) && item.quantityPrecision >= 0 && item.quantityPrecision <= 6
            ? item.quantityPrecision
            : 0;
          const factor = 10 ** precision;
          return Math.round(item.quantity * repeat.multiplier * factor) / factor;
        };
        giftItems = items.map((item) => ({
          key: item.key,
          kind: item.kind,
          ...(item.offerId ? { offerId: item.offerId } : {}),
          ...(item.bundleId ? { bundleId: item.bundleId } : {}),
          ...(item.bundleRevision !== undefined ? { bundleRevision: item.bundleRevision } : {}),
          quantity: scaleQuantity(item),
          productTitle: item.productTitle,
          variantLabel: item.variantLabel ?? null,
          sellerId: item.sellerId,
          sellerName: item.sellerName,
          authorization,
          ...(item.provenance ? { provenance: { ...item.provenance } } : {}),
          ...(item.fixtureLabel ? { fixtureLabel: item.fixtureLabel } : {}),
        }));
        giftRepeatSets = repeat.multiplier;
        evidence.push(
          "gift-line",
          "gift-version:2",
          `gift-items:${giftItems.length}`,
          reward.design?.repeatEnabled === true ? `gift-repeat-sets:${repeat.multiplier}` : "gift-once",
        );
        if (repeat.capApplied) evidence.push("gift-repeat-cap-applied");
        if (hasFixture) evidence.push("gift-fixture:" + PREVIEW_GIFT_HARNESS_LABEL);
        evidence.push("gift-value-excluded-from-cash-discount");
        break;
      }
      const lines = previewSelectLines(reward.target, context.lines, context.facts);
      const quantity = lines.reduce((sum, line) => sum + line.quantity, 0);
      if (quantity < reward.triggerQty) {
        evidence.push("trigger-quantity-not-met");
        break;
      }
      const mode = previewGiftMode(reward) ?? "different";
      if (mode === "choice") {
        const choices = (reward.choices ?? []).filter(Boolean);
        const chooseCount = reward.chooseCount ?? 1;
        if (choices.length === 0 || !Number.isInteger(chooseCount) || chooseCount < 1 || chooseCount > choices.length) {
          evidence.push("invalid-choice-count");
          break;
        }
        benefitMinor = reward.giftUnitPriceMinor * reward.giftQty * chooseCount;
        evidence.push("gift-choice", `choices:${choices.length}`, `choose:${chooseCount}`);
      } else if (mode === "pack") {
        const components = reward.components ?? [];
        if (components.length === 0) {
          evidence.push("empty-gift-pack");
          break;
        }
        benefitMinor = components.reduce((sum, component) => sum + Math.max(0, component.unitPriceMinor) * Math.max(0, component.quantity), 0);
        evidence.push("gift-pack", `components:${components.length}`);
      } else {
        benefitMinor = reward.giftUnitPriceMinor * reward.giftQty;
        evidence.push(mode === "same" ? "gift-same-offer" : "gift-different-offer");
      }
      evidence.push("gift-line", `inventory:${reward.inventoryPolicy}`);
      break;
    }
    case "bundle-price": {
      const outcome = previewBundleSpecialPriceOutcome(reward, context.lines);
      allocations = outcome.allocations;
      benefitMinor = outcome.amountMinor;
      evidence.push(...outcome.evidence);
      break;
    }
    case "shipping": {
      const methods = reward.targetMethods.filter(Boolean);
      if ((reward.design?.methodMode === "selected" && methods.length === 0) || (methods.length > 0 && !methods.includes(context.facts.shippingMethod))) {
        evidence.push("shipping-method-not-targeted");
        break;
      }
      const sellerScope = context.shippingSellerScope;
      if (sellerScope && sellerScope.cartSellerIds.length > 1 && sellerScope.cartSellerIds.some((sellerId) => !sellerScope.contextSellerIds.includes(sellerId))) {
        evidence.push(PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER);
        break;
      }
      if (!Number.isFinite(context.shippingCostMinor) || context.shippingCostMinor < 0) { evidence.push("shipping-quote-invalid"); break; }
      if (reward.mode === "free") benefitMinor = context.shippingCostMinor;
      else if (reward.mode === "percentage") {
        const rate = reward.percentageBps ?? 0;
        if (!Number.isSafeInteger(rate) || rate <= 0 || rate > 10000) { evidence.push("shipping-rate-invalid"); break; }
        benefitMinor = Math.min(context.shippingCostMinor, previewApplyRate(context.shippingCostMinor, rate));
      } else if (reward.mode === "fixed") {
        const amount = reward.amountMinor ?? 0;
        if (!Number.isFinite(amount) || amount <= 0) { evidence.push("shipping-amount-invalid"); break; }
        benefitMinor = Math.min(amount, context.shippingCostMinor);
      }
      evidence.push(`shipping:${reward.mode}`);
      break;
    }
    case "deferred-credit": {
      if (reward.design?.creditVersion === 2) {
        const expiry = reward.design.creditExpiryDays;
        const cap = reward.design.creditCapMinor;
        const expiryValid = expiry === null || (typeof expiry === "number" && Number.isSafeInteger(expiry) && expiry > 0);
        const rateValid = Number.isSafeInteger(reward.percentageBps) && (reward.percentageBps ?? 0) > 0 && (reward.percentageBps ?? 0) <= 10000;
        const amountValid = Number.isSafeInteger(reward.amountMinor) && (reward.amountMinor ?? 0) > 0;
        const capValid = reward.mode === "percentage"
          ? cap == null || (typeof cap === "number" && Number.isSafeInteger(cap) && cap > 0)
          : cap == null;
        if ((reward.mode === "percentage" ? !rateValid : !amountValid) || !expiryValid || !capValid
          || reward.destination !== "wallet" || reward.design.repeatEnabled === true) {
          evidence.push("credit-policy-invalid");
          break;
        }
        const discounts = context.finalLineDiscountsMinor;
        if (!discounts) {
          // Net basis depends on final direct merchandise discounts; never fall back to gross value.
          evidence.push("credit-awaiting-net-basis");
          break;
        }
        const lines = context.scopeOfferIds
          ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId))
          : [...context.lines];
        const basis = previewNetEligibleMerchandise(lines, discounts);
        if (!basis.ok) {
          evidence.push("credit-base-invalid");
          break;
        }
        const { netBase, netByLine } = basis;
        creditBasisMinor = netBase;
        evidence.push("credit-basis:net-merchandise", `credit-net:${netBase}`);
        if (context.scopeOfferIds) evidence.push("scope-targets");
        if (netBase <= 0 || lines.length === 0) {
          evidence.push("credit-zero-net");
          break;
        }
        if (reward.mode === "amount") {
          benefitMinor = Math.min(reward.amountMinor!, netBase);
          if (reward.amountMinor! > netBase) evidence.push("credit-capped-to-net");
        } else {
          const raw = previewApplyRate(netBase, reward.percentageBps!);
          benefitMinor = cap != null ? Math.min(raw, cap) : raw;
          if (cap != null && raw > cap) evidence.push("credit-cap-applied");
        }
        if (!Number.isSafeInteger(benefitMinor) || benefitMinor < 0) {
          benefitMinor = 0;
          evidence.push("credit-benefit-invalid");
          break;
        }
        allocations = previewAllocateOverNet(benefitMinor, lines, netByLine);
        evidence.push(`deferred:${reward.destination}`, "post-order", "deferred-obligation");
        break;
      }
      if (context.scopeOfferIds) {
        const lines = context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId));
        const base = lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
        if (base <= 0) { evidence.push("no-target-lines"); break; }
        benefitMinor = reward.mode === "amount"
          ? Math.min(Math.max(0, reward.amountMinor ?? 0), base)
          : previewApplyRate(base, reward.percentageBps ?? 0);
        allocations = previewAllocateOverLines(benefitMinor, lines);
        evidence.push("scope-targets");
      } else {
        benefitMinor =
          reward.mode === "amount"
            ? Math.max(0, reward.amountMinor ?? 0)
            : previewApplyRate(context.cartSubtotalMinor, reward.percentageBps ?? 0);
      }
      evidence.push(`deferred:${reward.destination}`, "post-order");
      break;
    }
    case "loyalty-points": {
      if (reward.design?.loyaltyVersion === 2) {
        const positiveInteger = (value: unknown): value is number =>
          typeof value === "number" && Number.isSafeInteger(value) && value > 0;
        const fixed = reward.mode === "fixed";
        const pointsPer = fixed ? reward.fixedPoints : reward.design.pointsPerIncrement;
        const increment = reward.design.incrementMinor;
        if ((!fixed && reward.mode !== "multiplier") || !positiveInteger(pointsPer)
          || (!fixed && !positiveInteger(increment)) || reward.design.repeatEnabled === true) {
          evidence.push("loyalty-policy-invalid");
          break;
        }
        if (previewFundingMode(reward.funding) === "shared") {
          // Point cost has no authoritative valuation, so shared co-funding cannot be split.
          evidence.push("loyalty-cofunding-valuation");
          break;
        }
        const discounts = context.finalLineDiscountsMinor;
        if (!discounts) {
          // Net basis depends on final direct merchandise discounts; never fall back to gross value.
          evidence.push("loyalty-awaiting-net-basis");
          break;
        }
        const lines = context.scopeOfferIds
          ? context.lines.filter((line) => context.scopeOfferIds!.has(line.offerId))
          : [...context.lines];
        const basis = previewNetEligibleMerchandise(lines, discounts);
        if (!basis.ok) {
          evidence.push("loyalty-base-invalid");
          break;
        }
        evidence.push("loyalty-basis:net-merchandise", `loyalty-net:${basis.netBase}`);
        if (context.scopeOfferIds) evidence.push("scope-targets");
        if (basis.netBase <= 0 || lines.length === 0) {
          evidence.push("loyalty-zero-net");
          break;
        }
        let awarded = 0;
        if (fixed) {
          awarded = pointsPer;
          evidence.push("points:fixed");
        } else {
          try {
            const increments = BigInt(basis.netBase) / BigInt(increment!);
            const total = increments * BigInt(pointsPer);
            if (total > BigInt(Number.MAX_SAFE_INTEGER)) {
              evidence.push("loyalty-overflow");
              break;
            }
            awarded = Number(total);
          } catch {
            evidence.push("loyalty-base-invalid");
            break;
          }
          if (awarded <= 0) {
            evidence.push("loyalty-below-increment");
            break;
          }
          evidence.push("points:multiplier");
        }
        if (!Number.isSafeInteger(awarded) || awarded <= 0) {
          evidence.push("loyalty-overflow");
          break;
        }
        base.points = awarded;
        evidence.push("loyalty-once", "loyalty-estimated", "loyalty-pending-program", "points-separate-from-monetary");
        break;
      }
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
    ...(gifts.length > 0 ? { gifts } : {}),
    ...(giftItems.length > 0 ? { giftItems } : {}),
    ...(giftChoice ? { giftChoice } : {}),
    ...(giftRepeatSets !== undefined ? { giftRepeatSets } : {}),
    funding: tierFunding ?? previewSplitFunding(benefitMinor, reward.funding),
    ...(creditBasisMinor !== undefined ? { creditBasisMinor } : {}),
    evidence,
  };
}
