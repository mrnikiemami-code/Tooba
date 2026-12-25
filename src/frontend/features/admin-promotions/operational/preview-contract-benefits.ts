/**
 * Forward mapping of approved preview benefit/reward authoring fields onto Promotion contract
 * benefit inputs. Anything the server contract cannot represent returns a blocking issue.
 */
import type {
  CampaignContractBenefitCapInput,
  CampaignContractBenefitInput,
  CampaignContractCombinationItemInput,
  CampaignContractGiftRowInput,
  CampaignContractSetPriceTargetInput,
  CampaignContractTierCapInput,
  CampaignContractTierComponentInput,
  CampaignContractTierInput,
} from "../api/campaign-contract-api.ts";
import { emptyContractBenefitBase } from "../api/contract-draft.ts";
import { readBundleRevisionKey, bundleRevisionKey } from "../api/campaign-bundle-revisions.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import { previewGiftMode } from "../approved/preview-model-reward-definition.ts";
import type { PreviewGiftItem } from "../approved/preview-gift-candidates-base.ts";
import { previewGiftIsV2 } from "../approved/preview-gift-candidates-base.ts";
import type { PreviewTierBenefit } from "../approved/preview-model-tiers.ts";
import type { PreviewBenefitCap, PreviewTierCapSet } from "../approved/preview-limits-model.ts";
import {
  previewBenefitCapUnit,
  previewExistingMoneyCap,
  previewIsLimitsV2,
  previewTierBenefitCapFor,
  previewTierBenefitKey,
} from "../approved/preview-limits-model.ts";
import { previewGiftItemsIssues, previewGiftRepeatTermsIssues, previewGiftV2Issues } from "../approved/preview-gift-candidates.ts";
import {
  previewTierIsV2,
  previewTierQuantityToScaled,
  previewTierV2Components,
  previewTierV2Mode,
  previewTierV2QuantityPrecision,
} from "../approved/preview-tier-v2.ts";
import { contractId, idsOf, isFiniteNumber, isIntIn, normalizeGuid, type ContractMapperIssue, type ContractMapperOptions } from "./preview-contract-core.ts";

function applyBenefitCaps(
  campaign: PreviewCampaign,
  reward: PreviewReward,
  benefit: CampaignContractBenefitInput,
  issues: ContractMapperIssue[],
): void {
  const natural = previewBenefitCapUnit(reward.kind);
  const v2 = previewIsLimitsV2(campaign.limitsV2) ? campaign.limitsV2 : null;
  const explicit = v2 ? v2.benefitCaps[reward.id] : undefined;
  const caps: CampaignContractBenefitCapInput[] = [];
  const legacy = previewExistingMoneyCap(reward);
  if (explicit) {
    if (natural !== null && explicit.unit !== natural) {
      issues.push({ code: "benefit.cap-unit-mismatch", detail: reward.id });
    } else {
      const amount = explicit.unit === "money" && legacy !== undefined ? legacy : explicit.amount;
      if (amount !== null && !isIntIn(amount, 0, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.cap-amount-invalid", detail: reward.id });
      else caps.push({ benefitId: benefit.benefitId, unit: explicit.unit, capAmount: amount });
    }
  } else if (typeof legacy === "number") {
    if (!isIntIn(legacy, 0, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.cap-amount-invalid", detail: reward.id });
    else caps.push({ benefitId: benefit.benefitId, unit: "money", capAmount: legacy });
  }
  if ((reward.kind === "line-target-price" || reward.kind === "bundle-price")
      && reward.design?.specialPriceQtyCap !== undefined) {
    const quantity = reward.design.specialPriceQtyCap;
    if (reward.kind === "bundle-price") {
      if (quantity !== null && !isIntIn(quantity, 0, Number.MAX_SAFE_INTEGER))
        issues.push({ code: "benefit.special-price-qty-cap-invalid", detail: reward.id });
      else caps.push({ benefitId: benefit.benefitId, unit: "count", capAmount: quantity });
    } else {
      const precision = reward.design.specialPriceQtyPrecision;
      if (!isIntIn(precision, 0, 6) || (quantity !== null && previewTierQuantityToScaled(quantity, precision ?? 0, true) === null))
        issues.push({ code: "benefit.special-price-qty-cap-invalid", detail: reward.id });
      else caps.push({ benefitId: benefit.benefitId, unit: "quantity", capAmount: null, quantityAmount: quantity, quantityPrecision: precision! });
    }
  }
  if (reward.kind === "line-target-price" && reward.design?.specialPriceLegacyCountCap !== undefined) {
    const count = reward.design.specialPriceLegacyCountCap;
    if (count !== null && !isIntIn(count, 0, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.cap-amount-invalid", detail: reward.id });
    else caps.push({ benefitId: benefit.benefitId, unit: "count", capAmount: count });
  }
  benefit.caps = caps;
}

function mapGiftRows(
  reward: PreviewReward,
  benefitId: string,
  items: readonly PreviewGiftItem[],
  issues: ContractMapperIssue[],
): CampaignContractGiftRowInput[] {
  const rows: CampaignContractGiftRowInput[] = [];
  for (const item of items) {
    const key = typeof item.key === "string" && item.key ? item.key : `item:${rows.length}`;
    // Preserve a persisted server row identity verbatim; only derive a deterministic id for a
    // genuinely new row, so an unrelated edit never renumbers an already-saved gift row.
    const preservedRowId = normalizeGuid(item.rowId);
    const rowId = preservedRowId ?? contractId(benefitId, "gift-row", key);
    if (previewTierQuantityToScaled(item.quantity, item.kind === "bundle" ? 0 : item.quantityPrecision ?? 0) === null || item.quantity >= 1e14) {
      issues.push({ code: "benefit.gift-quantity-invalid", detail: reward.id });
      continue;
    }
    if (item.kind === "offer") {
      const offerId = normalizeGuid(item.offerId);
      if (!offerId) {
        issues.push({ code: "benefit.gift-offer-not-guid", detail: item.offerId ?? key });
        continue;
      }
      rows.push({ rowId, rowKind: "offer", offerId, bundleId: null, bundleRevision: null, quantity: item.quantity });
      continue;
    }
    const bundleId = normalizeGuid(item.bundleId);
    if (!bundleId) {
      issues.push({ code: "benefit.gift-bundle-not-guid", detail: item.bundleId ?? key });
      continue;
    }
    const revision = item.bundleRevision;
    if (!isIntIn(revision, 1, Number.MAX_SAFE_INTEGER)) {
      issues.push({ code: "benefit.gift-bundle-revision-invalid", detail: key });
      continue;
    }
    // The reference Offer is the owner's explicit choice, never derived from bundle components.
    // Absent or unresolved selection fails closed instead of silently picking a component Offer.
    const referenceOfferId = normalizeGuid(item.referenceOfferId);
    if (!referenceOfferId) {
      issues.push({ code: "benefit.gift-reference-offer-unresolved", detail: `${bundleId}@${revision}` });
      continue;
    }
    rows.push({ rowId, rowKind: "bundle", offerId: referenceOfferId, bundleId, bundleRevision: revision, quantity: item.quantity });
  }
  return rows;
}

function mapGiftBenefit(
  campaign: PreviewCampaign,
  reward: Extract<PreviewReward, { kind: "gift-line" }>,
  base: CampaignContractBenefitInput,
  issues: ContractMapperIssue[],
): void {
  const design = reward.design;
  if (!design || design.giftVersion !== 2 || !previewGiftIsV2(design)) {
    issues.push({ code: "benefit.legacy-gift-shape-unsupported", detail: reward.id });
    return;
  }
  const items = design.giftItems ?? [];
  const giftMode = previewGiftMode(reward);
  if (giftMode === "choice") {
    if (reward.chooseCount !== undefined && reward.chooseCount !== null && reward.chooseCount !== 1) {
      issues.push({ code: "benefit.gift-choice-count-invalid", detail: reward.id });
    }
    for (const issue of previewGiftV2Issues({
      giftMode: "choice",
      items,
      chooseCount: 1,
      repeatEnabled: design.repeatEnabled === true,
      repeatStep: design.repeatStep ?? null,
      repeatCap: design.repeatCap ?? null,
    })) {
      issues.push({ code: `benefit.gift-issue:${issue.code}`, detail: reward.id });
    }
    if (items.some(item => item.quantity !== 1)) issues.push({ code: "benefit.gift-choice-quantity-not-one", detail: reward.id });
    base.family = "gift_choice";
    base.chooseCount = 1;
    base.receiptMode = "once";
    base.repeatStep = null;
    base.repeatCap = null;
  } else {
    const family = giftMode === "pack" ? "gift_bundle" : "gift_product";
    for (const issue of previewGiftItemsIssues(items, { mode: "all" })) {
      issues.push({ code: `benefit.gift-issue:${issue.code}`, detail: reward.id });
    }
    for (const issue of previewGiftRepeatTermsIssues("all", {
      repeatEnabled: design.repeatEnabled === true,
      repeatStep: design.repeatStep ?? null,
      repeatCap: design.repeatCap ?? null,
    })) {
      issues.push({ code: `benefit.gift-issue:${issue.code}`, detail: reward.id });
    }
    if (family === "gift_bundle" && items.some(item => item.kind !== "bundle")) {
      issues.push({ code: "benefit.gift-bundle-requires-bundle-rows", detail: reward.id });
    }
    base.family = family;
    base.chooseCount = null;
    if (design.repeatEnabled === true) {
      base.receiptMode = "repeating";
      base.repeatStep = isFiniteNumber(design.repeatStep) && design.repeatStep > 0 ? design.repeatStep : null;
      base.repeatCap = isIntIn(design.repeatCap, 1, Number.MAX_SAFE_INTEGER) ? design.repeatCap : null;
    } else {
      base.receiptMode = "once";
      base.repeatStep = null;
      base.repeatCap = null;
    }
  }
  base.giftItems = mapGiftRows(reward, base.benefitId, items, issues);
}

function mapTieredBenefit(
  campaign: PreviewCampaign,
  reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>,
  base: CampaignContractBenefitInput,
  issues: ContractMapperIssue[],
): void {
  if ((reward.repeatEvery ?? null) !== null || (reward.repeatCap ?? null) !== null) {
    issues.push({ code: "benefit.tier-repeat-unsupported", detail: reward.id });
  }
  if (!previewTierIsV2(reward)) {
    issues.push({ code: "benefit.legacy-tier-shape-unsupported", detail: reward.id });
    return;
  }
  const basis = reward.kind === "quantity-tier" ? "quantity" : "spend";
  base.form = "tiered";
  base.family = null;
  base.tierBasis = basis;
  base.tierMode = previewTierV2Mode(reward);
  base.quantityPrecision = basis === "quantity" ? previewTierV2QuantityPrecision(reward) : null;
  // Tiered benefits have no single-receipt or repeat discriminator in the owning contract.
  base.receiptMode = null;
  const ids = idsOf(campaign.id, reward.id);
  const v2 = previewIsLimitsV2(campaign.limitsV2) ? campaign.limitsV2 : null;
  const capsByTier = v2 ? v2.tierCaps[reward.id] : undefined;

  const tiers: CampaignContractTierInput[] = [];
  let previousTo: number | null = null;
  for (const tier of reward.tiers) {
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) {
      issues.push({ code: "benefit.tier-repeat-unsupported", detail: tier.id });
    }
    if (tier.includeMin === false) issues.push({ code: "benefit.tier-lower-bound-exclusive-unsupported", detail: tier.id });
    if (tier.includeMax !== true) issues.push({ code: "benefit.tier-upper-bound-exclusive-unsupported", detail: tier.id });
    const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
    const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
    let quantityFrom: number | null = null;
    let quantityTo: number | null = null;
    let spendFromMinor: number | null = null;
    let spendToMinor: number | null = null;
    if (from === null || to === null) {
      issues.push({ code: "benefit.tier-bounds-incomplete", detail: tier.id });
    } else if (basis === "quantity") {
      if (!isFiniteNumber(from) || !isFiniteNumber(to) || to < from
          || previewTierQuantityToScaled(from, base.quantityPrecision ?? 0) === null
          || previewTierQuantityToScaled(to, base.quantityPrecision ?? 0) === null) {
        issues.push({ code: "benefit.tier-bounds-invalid", detail: tier.id });
      } else {
        quantityFrom = from;
        quantityTo = to;
        if (previousTo !== null && from <= previousTo) issues.push({ code: "benefit.tier-bounds-order", detail: tier.id });
        previousTo = to;
      }
    } else {
      if (!isIntIn(from, 0, Number.MAX_SAFE_INTEGER) || !isIntIn(to, 0, Number.MAX_SAFE_INTEGER) || from <= 0 || to < from) {
        issues.push({ code: "benefit.tier-bounds-invalid", detail: tier.id });
      } else {
        spendFromMinor = from;
        spendToMinor = to;
        if (previousTo !== null && from <= previousTo) issues.push({ code: "benefit.tier-bounds-order", detail: tier.id });
        previousTo = to;
      }
    }
    if (tier.benefits?.some(benefit => benefit.kind === "gift-choice")) {
      issues.push({ code: "benefit.tier-gift-choice-unsupported", detail: tier.id });
    }
    const tierId = ids.tierId(tier.id);
    const components: CampaignContractTierComponentInput[] = [];
    const gifts: CampaignContractGiftRowInput[] = [];
    type Entry =
      | { key: string; kind: "component"; componentId: string; previewKind: string; previewBenefit: PreviewTierBenefit; unit: string }
      | { key: string; kind: "gift_row"; tierGiftId: string; unit: string };
    const entries: Entry[] = [];
    const parsed = previewTierV2Components(tier);
    if (parsed.percentage) {
      const bps = parsed.percentage.percentageBps;
      if (!isIntIn(bps, 1, 10000)) issues.push({ code: "benefit.tier-percentage-invalid", detail: tier.id });
      const componentId = normalizeGuid(parsed.percentage.componentId) ?? contractId(tierId, "component", "percentage");
      components.push({ componentId, componentKind: "percentage", percentageBps: isIntIn(bps, 1, 10000) ? bps : null, amountMinor: null });
      entries.push({
        key: previewTierBenefitKey(tier.id, parsed.percentage),
        kind: "component", componentId, previewKind: "percentage", previewBenefit: parsed.percentage, unit: "money",
      });
    }
    if (parsed.fixed) {
      const amount = parsed.fixed.amountMinor;
      if (!isIntIn(amount, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.tier-fixed-invalid", detail: tier.id });
      const componentId = normalizeGuid(parsed.fixed.componentId) ?? contractId(tierId, "component", "fixed");
      components.push({ componentId, componentKind: "fixed", percentageBps: null, amountMinor: isIntIn(amount, 1, Number.MAX_SAFE_INTEGER) ? amount : null });
      entries.push({
        key: previewTierBenefitKey(tier.id, parsed.fixed),
        kind: "component", componentId, previewKind: "fixed", previewBenefit: parsed.fixed, unit: "money",
      });
    }
    for (const gift of parsed.gifts) {
      if (gift.giftQuantityMetadataPending || gift.giftFixtureLabel) {
        issues.push({ code: "benefit.tier-gift-quantity-invalid", detail: tier.id });
        continue;
      }
      const offerId = normalizeGuid(gift.giftOfferId);
      if (!offerId) {
        issues.push({ code: "benefit.tier-gift-offer-not-guid", detail: `${tier.id}:${gift.giftOfferId ?? ""}` });
        continue;
      }
      const bundleId = normalizeGuid(gift.giftBundleId);
      const bundleRevision = gift.giftBundleRevision ?? null;
      if ((gift.giftBundleId && !bundleId) || (bundleId ? !isIntIn(bundleRevision, 1, Number.MAX_SAFE_INTEGER) : bundleRevision !== null)) {
        issues.push({ code: "benefit.tier-gift-bundle-invalid", detail: tier.id });
        continue;
      }
      const precision = bundleId ? 0 : gift.giftQuantityPrecision ?? 0;
      const scaled = previewTierQuantityToScaled(gift.giftQty, precision);
      const quantum = gift.giftQuantityStep == null ? null : previewTierQuantityToScaled(gift.giftQuantityStep, precision);
      if (gift.giftQty === null || scaled === null || gift.giftQty >= 1e14
          || (gift.giftQuantityStep != null && (quantum === null || scaled % quantum !== 0))) {
        issues.push({ code: "benefit.tier-gift-quantity-invalid", detail: `${tier.id}:${offerId}` });
        continue;
      }
      const rowId = normalizeGuid(gift.giftRowId) ?? contractId(tierId, "tier-gift", bundleId ? `bundle:${bundleId}@${bundleRevision}` : offerId);
      gifts.push({ rowId, rowKind: bundleId ? "bundle" : "offer", offerId, bundleId, bundleRevision, quantity: gift.giftQty });
      entries.push({ key: previewTierBenefitKey(tier.id, gift), kind: "gift_row", tierGiftId: rowId, unit: "count" });
    }
    if (components.length === 0 && gifts.length === 0) issues.push({ code: "benefit.tier-empty", detail: tier.id });

    const caps: CampaignContractTierCapInput[] = [];
    const capSet: PreviewTierCapSet | undefined = capsByTier ? capsByTier[tier.id] : undefined;
    if (capSet) {
      const usedKeys = new Set<string>();
      for (const entry of entries) {
        let cap: PreviewBenefitCap | null = capSet.benefitCaps[entry.key] ?? null;
        if (cap) usedKeys.add(entry.key);
        else if (entry.kind === "component") {
          cap = previewTierBenefitCapFor(capSet, tier.id, entry.previewBenefit);
          if (cap) {
            for (const key of Object.keys(capSet.benefitCaps)) {
              if (key.startsWith(`${tier.id}:${entry.previewKind}:`)) usedKeys.add(key);
            }
          }
        }
        if (!cap) continue;
        if (cap.unit !== entry.unit) {
          issues.push({ code: "benefit.tier-cap-unit-mismatch", detail: `${tier.id}:${entry.key}` });
          continue;
        }
        if (cap.amount !== null && !isIntIn(cap.amount, 0, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.tier-cap-amount-invalid", detail: `${tier.id}:${entry.key}` });
          continue;
        }
        const capId = normalizeGuid(cap.capId) ?? contractId(tierId, "tier-cap", entry.key);
        caps.push(entry.kind === "component"
          ? { capId, targetKind: "component", componentId: entry.componentId, tierGiftId: null, unit: entry.unit, capAmount: cap.amount }
          : { capId, targetKind: "gift_row", componentId: null, tierGiftId: entry.tierGiftId, unit: entry.unit, capAmount: cap.amount });
      }
      for (const key of Object.keys(capSet.benefitCaps)) {
        if (!usedKeys.has(key)) issues.push({ code: "benefit.tier-cap-target-unresolved", detail: key });
      }
      if (capSet.aggregateMinor !== null || capSet.aggregateCapId) {
        if (components.length < 2) {
          issues.push({ code: "benefit.tier-aggregate-requires-two-components", detail: tier.id });
        } else if (capSet.aggregateMinor !== null && !isIntIn(capSet.aggregateMinor, 0, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.tier-cap-amount-invalid", detail: `${tier.id}:aggregate` });
        } else {
          caps.push({
            capId: normalizeGuid(capSet.aggregateCapId) ?? contractId(tierId, "tier-cap", "aggregate"),
            targetKind: "aggregate", componentId: null, tierGiftId: null, unit: "money", capAmount: capSet.aggregateMinor,
          });
        }
      }
    }
    tiers.push({ tierId, basis, quantityFrom, quantityTo, spendFromMinor, spendToMinor, components, gifts, caps });
  }
  if (reward.tiers.length === 0) issues.push({ code: "benefit.tier-empty", detail: reward.id });
  base.tiers = tiers;
}

export function mapBenefit(
  campaign: PreviewCampaign,
  reward: PreviewReward,
  currency: string,
  options: ContractMapperOptions,
  issues: ContractMapperIssue[],
): CampaignContractBenefitInput | null {
  const ids = idsOf(campaign.id, reward.id);
  const base = emptyContractBenefitBase(ids.benefitId);
  const design = reward.design;
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": {
      if (reward.kind === "line-percentage" && (reward.target.kind !== "all" || (reward.target.excludeIds ?? []).length > 0)) {
        issues.push({ code: "benefit.target-selector-unsupported", detail: reward.id });
      }
      if (reward.kind === "cart-percentage" && reward.minSubtotalMinor !== null) {
        issues.push({ code: "benefit.min-subtotal-unsupported", detail: reward.id });
      }
      base.family = "percentage_off";
      base.receiptMode = "once";
      if (!isIntIn(reward.percentageBps, 0, 10000)) issues.push({ code: "benefit.percentage-invalid", detail: reward.id });
      base.percentageBps = isIntIn(reward.percentageBps, 0, 10000) ? reward.percentageBps : null;
      break;
    }
    case "line-fixed":
    case "cart-fixed": {
      if (reward.kind === "line-fixed" && (reward.target.kind !== "all" || (reward.target.excludeIds ?? []).length > 0)) {
        issues.push({ code: "benefit.target-selector-unsupported", detail: reward.id });
      }
      if (reward.kind === "cart-fixed" && reward.minSubtotalMinor !== null) {
        issues.push({ code: "benefit.min-subtotal-unsupported", detail: reward.id });
      }
      base.family = "fixed_amount_off";
      if (!isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.amount-invalid", detail: reward.id });
      base.amountMinor = isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER) ? reward.amountMinor : null;
      if (reward.kind === "line-fixed" && design?.fixedMode === "combination") {
        base.fixedMode = "repeating_combination";
        base.receiptMode = "repeating";
        const rows = design.combinationQuantities ?? [];
        if (rows.length === 0) issues.push({ code: "benefit.combination-empty", detail: reward.id });
        if (rows.length > 50) issues.push({ code: "benefit.combination-limit", detail: reward.id });
        const seenProducts = new Set<string>();
        const items: CampaignContractCombinationItemInput[] = [];
        for (const row of rows) {
          const productId = normalizeGuid(row.productId);
          if (!productId) {
            issues.push({ code: "benefit.combination-product-not-guid", detail: row.productId });
            continue;
          }
          if (seenProducts.has(productId)) {
            issues.push({ code: "benefit.combination-product-duplicate", detail: productId });
            continue;
          }
          seenProducts.add(productId);
          if (!isIntIn(row.quantity, 1, Number.MAX_SAFE_INTEGER)) {
            issues.push({ code: "benefit.combination-quantity-invalid", detail: productId });
            continue;
          }
          items.push({ combinationItemId: normalizeGuid(row.combinationItemId) ?? ids.combinationItemId(productId), productId, requiredQuantity: row.quantity });
        }
        base.combinationItems = items;
      } else {
        const perUnit = reward.kind === "line-fixed" && (design?.fixedMode === "per-unit" || design?.amountBasis === "per-unit");
        base.fixedMode = perUnit ? "per_unit" : "total";
        base.receiptMode = "once";
      }
      break;
    }
    case "line-target-price": {
      const matrix = design?.scopedPriceMode === "items";
      const prices = design?.offerPrices ?? [];
      const bundlePrices = design?.bundlePrices ?? [];
      const matrixIds = reward.target.kind === "offer" ? reward.target.ids.map(normalizeGuid) : [];
      const exactMatrixIds = matrixIds.length === prices.length && new Set(matrixIds).size === matrixIds.length
        && matrixIds.every(id => id !== null && prices.some(row => normalizeGuid(row.offerId) === id));
      if ((matrix ? !exactMatrixIds : reward.target.kind !== "all") || (reward.target.excludeIds ?? []).length > 0) {
        issues.push({ code: "benefit.target-selector-unsupported", detail: reward.id });
      }
      base.family = "set_price";
      base.setPriceVariant = "unit";
      base.receiptMode = "once";
      if (!matrix && ((design?.scopedPriceScopeKey ?? "") !== "" || design?.scopedPriceBinding !== undefined
          || bundlePrices.length > 0)) {
        issues.push({ code: "benefit.scoped-prices-unsupported", detail: reward.id });
      }
      if (matrix) {
        if (reward.priceMinor !== 0 || design?.offerSelection || (design?.scopedPriceBinding !== undefined && !/^[a-f0-9]{64}$/.test(design.scopedPriceBinding))) {
          issues.push({ code: "benefit.scoped-prices-unsupported", detail: reward.id });
        }
        base.setPriceScopeMode = "items";
        base.setPriceScopeBinding = design?.scopedPriceBinding ?? null;
      }
      if (prices.length + bundlePrices.length === 0) {
        issues.push({
          code: design?.offerSelection ? "benefit.set-price-selection-unresolved" : "benefit.set-price-targets-empty",
          detail: reward.id,
        });
      }
      if (prices.length + bundlePrices.length > 60) issues.push({ code: "benefit.set-price-target-limit", detail: reward.id });
      const targets: CampaignContractSetPriceTargetInput[] = [];
      const seenOffers = new Set<string>();
      for (const row of prices.slice(0, 60)) {
        const offerId = normalizeGuid(row.offerId);
        if (!offerId) {
          issues.push({ code: "benefit.set-price-offer-not-guid", detail: row.offerId });
          continue;
        }
        if (seenOffers.has(offerId)) {
          issues.push({ code: "benefit.set-price-offer-duplicate", detail: offerId });
          continue;
        }
        seenOffers.add(offerId);
        if (!isIntIn(row.priceMinor, 1, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.set-price-amount-invalid", detail: offerId });
          continue;
        }
        const rowCurrency = (row.currency ?? (matrix ? "" : currency)).trim().toUpperCase();
        if (rowCurrency !== currency) {
          issues.push({ code: "benefit.set-price-currency-mismatch", detail: offerId });
          continue;
        }
        const targetId = row.targetId === undefined ? ids.setPriceTargetId(offerId) : normalizeGuid(row.targetId);
        if (!targetId || targets.some(t => t.targetId === targetId)
            || matrix && row.currentMinor !== undefined && !(isIntIn(row.currentMinor, 1, Number.MAX_SAFE_INTEGER) && row.priceMinor < row.currentMinor)) {
          issues.push({ code: "benefit.set-price-amount-invalid", detail: offerId });
          continue;
        }
        targets.push({ targetId, offerId, specialPriceMinor: row.priceMinor, currency });
      }
      const seenBundles = new Set<string>();
      for (const row of bundlePrices.slice(0, 60)) {
        const key = readBundleRevisionKey({ bundleId: row.bundleId, bundleRevision: row.version });
        const identity = key ? bundleRevisionKey(key) : null;
        const targetId = identity && (row.targetId === undefined ? ids.setPriceTargetId("bundle:" + identity) : normalizeGuid(row.targetId));
        if (!matrix || !key || !identity || !targetId || seenBundles.has(identity) || targets.some(t => t.targetId === targetId)
            || !isIntIn(row.priceMinor, 1, Number.MAX_SAFE_INTEGER) || row.currency !== currency
            || row.currentMinor !== undefined && !(isIntIn(row.currentMinor, 1, Number.MAX_SAFE_INTEGER) && row.priceMinor < row.currentMinor)) {
          issues.push({ code: "benefit.scoped-prices-unsupported", detail: reward.id });
          continue;
        }
        seenBundles.add(identity);
        targets.push({ targetId, targetKind: "bundle", offerId: null, ...key, specialPriceMinor: row.priceMinor, currency });
      }
      base.setPriceTargets = targets;
      break;
    }
    case "bundle-price": {
      base.family = "set_price";
      base.setPriceVariant = "bundle";
      base.receiptMode = "once";
      if ((design?.scopedPriceScopeKey ?? "") !== "" || (design?.bundlePrices?.length ?? 0) > 0) {
        issues.push({ code: "benefit.scoped-prices-unsupported", detail: reward.id });
      }
      const bundleId = normalizeGuid(design?.bundleId);
      if (!bundleId) {
        issues.push({ code: "benefit.bundle-id-required", detail: reward.id });
      } else {
        base.bundleId = bundleId;
        const revision = design?.persistedBundleRevision?.bundleId === bundleId
          ? design.persistedBundleRevision.revision : options.bundleRevisionOf?.(bundleId) ?? null;
        if (!isIntIn(revision, 1, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.bundle-revision-unresolved", detail: bundleId });
        } else {
          base.bundleRevision = revision;
        }
      }
      if (reward.completeness === "choose-n") {
        base.bundleCompositionMode = "choose_n";
        if (!isIntIn(reward.chooseCount, 1, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.choose-n-count-invalid", detail: reward.id });
        } else {
          base.chooseNCount = reward.chooseCount;
        }
      } else {
        base.bundleCompositionMode = "fixed_all_of";
        base.chooseNCount = null;
      }
      if (!isIntIn(reward.priceMinor, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.bundle-price-invalid", detail: reward.id });
      base.bundlePriceMinor = isIntIn(reward.priceMinor, 1, Number.MAX_SAFE_INTEGER) ? reward.priceMinor : null;
      break;
    }
    case "gift-line": {
      mapGiftBenefit(campaign, reward, base, issues);
      break;
    }
    case "shipping": {
      base.family = "shipping_discount";
      base.receiptMode = "once";
      base.shippingDiscountKind = reward.mode;
      const methods = [...new Set(reward.targetMethods.map(method => method.trim()).filter(Boolean))];
      const methodMode = design?.methodMode ?? (methods.length > 0 ? "selected" : "all");
      if (methodMode === "selected") {
        base.shippingMethodScope = "selected";
        if (methods.length === 0) issues.push({ code: "benefit.shipping-methods-empty", detail: reward.id });
        if (methods.length > 200) issues.push({ code: "benefit.shipping-methods-limit", detail: reward.id });
        if (methods.some(method => method.length > 64)) issues.push({ code: "benefit.shipping-method-invalid", detail: reward.id });
        base.shippingMethods = methods.slice(0, 200).filter(method => method.length <= 64);
      } else {
        // Inactive selected methods must not narrow the explicitly chosen all-authorized scope.
        base.shippingMethodScope = "all_authorized";
        base.shippingMethods = [];
      }
      if (reward.mode === "percentage") {
        if (!isIntIn(reward.percentageBps, 1, 10000)) issues.push({ code: "benefit.shipping-percentage-invalid", detail: reward.id });
        base.shippingPercentageBps = isIntIn(reward.percentageBps, 1, 10000) ? reward.percentageBps : null;
      } else if (reward.mode === "fixed") {
        if (!isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.shipping-amount-invalid", detail: reward.id });
        base.shippingAmountMinor = isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER) ? reward.amountMinor : null;
      }
      break;
    }
    case "deferred-credit": {
      if (design?.creditVersion !== 2) {
        issues.push({ code: "benefit.legacy-credit-shape-unsupported", detail: reward.id });
        break;
      }
      if (reward.destination !== "wallet") {
        issues.push({ code: "benefit.credit-destination-unsupported", detail: reward.destination });
      }
      if (design.repeatEnabled === true) issues.push({ code: "benefit.repeat-unsupported", detail: reward.id });
      base.family = "cashback";
      base.receiptMode = "once";
      base.creditVersion = 2;
      if (reward.mode === "amount") {
        base.creditKind = "fixed";
        if (!isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.credit-amount-invalid", detail: reward.id });
        base.creditAmountMinor = isIntIn(reward.amountMinor, 1, Number.MAX_SAFE_INTEGER) ? reward.amountMinor : null;
      } else {
        base.creditKind = "percentage";
        if (!isIntIn(reward.percentageBps, 1, 10000)) issues.push({ code: "benefit.credit-percentage-invalid", detail: reward.id });
        base.creditPercentageBps = isIntIn(reward.percentageBps, 1, 10000) ? reward.percentageBps : null;
      }
      const expiryDays = design.creditExpiryDays;
      if (expiryDays === null || expiryDays === undefined) {
        base.creditExpiryKind = "never";
        base.creditExpiryDays = null;
      } else if (!isIntIn(expiryDays, 1, Number.MAX_SAFE_INTEGER)) {
        issues.push({ code: "benefit.credit-expiry-invalid", detail: reward.id });
        base.creditExpiryKind = "never";
      } else {
        base.creditExpiryKind = "days";
        base.creditExpiryDays = expiryDays;
      }
      break;
    }
    case "loyalty-points": {
      if (design?.loyaltyVersion !== 2) {
        issues.push({ code: "benefit.legacy-loyalty-shape-unsupported", detail: reward.id });
        break;
      }
      if (design.repeatEnabled === true) issues.push({ code: "benefit.repeat-unsupported", detail: reward.id });
      base.family = "loyalty_points";
      base.receiptMode = "once";
      base.loyaltyVersion = 2;
      if (reward.mode === "fixed") {
        base.loyaltyAwardMode = "fixed";
        if (!isIntIn(reward.fixedPoints, 1, Number.MAX_SAFE_INTEGER)) issues.push({ code: "benefit.loyalty-points-invalid", detail: reward.id });
        base.loyaltyFixedPoints = isIntIn(reward.fixedPoints, 1, Number.MAX_SAFE_INTEGER) ? reward.fixedPoints : null;
      } else {
        base.loyaltyAwardMode = "per_spend_increment";
        const increment = design.incrementMinor;
        const points = design.pointsPerIncrement;
        if (!isIntIn(increment, 1, Number.MAX_SAFE_INTEGER) || !isIntIn(points, 1, Number.MAX_SAFE_INTEGER)) {
          issues.push({ code: "benefit.loyalty-terms-incomplete", detail: reward.id });
        }
        base.loyaltyIncrementMinor = isIntIn(increment, 1, Number.MAX_SAFE_INTEGER) ? increment : null;
        base.loyaltyPointsPerIncrement = isIntIn(points, 1, Number.MAX_SAFE_INTEGER) ? points : null;
      }
      break;
    }
    case "quantity-tier":
    case "spend-tier": {
      mapTieredBenefit(campaign, reward, base, issues);
      break;
    }
    case "nth-item":
    case "referral": {
      issues.push({ code: "benefit.unsupported-kind", detail: reward.kind });
      return null;
    }
  }
  applyBenefitCaps(campaign, reward, base, issues);
  return base;
}
