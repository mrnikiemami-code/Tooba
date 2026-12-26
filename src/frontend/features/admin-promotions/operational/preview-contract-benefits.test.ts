/**
 * F06: every required benefit/limit family round-trips losslessly through the Promotion contract,
 * and the owner-gated shapes (exclusive tier bounds, unavailable mixed bundle price) fail closed.
 * Physical and financial caps round-trip independently. The reverse mapper keeps
 * distinct Offer and Bundle tier gift identities, never dropping them silently.
 */
import assert from "node:assert/strict";
import { test } from "node:test";
import type { CampaignContractBenefitInput, CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import { emptyContractBenefitBase } from "../api/contract-draft.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import type { PreviewTierRow } from "../approved/preview-model-tiers.ts";
import type { PreviewGiftItem } from "../approved/preview-gift-candidates-base.ts";
import { previewGiftBundleKey } from "../approved/preview-gift-candidates-base.ts";
import { mapBenefit } from "./preview-contract-benefits.ts";
import { mapPreviewCampaignToContractDocument } from "./preview-contract-mapper.ts";
import { fromServerContractSnapshot } from "./preview-contract-reverse.ts";
import type { ContractMapperIssue } from "./preview-contract-core.ts";

const CAMPAIGN = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const REWARD = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const OFFER = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";
const OFFER2 = "dddddddd-dddd-4ddd-8ddd-dddddddddddd";
const BUNDLE = "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee";
const BUNDLE2 = "ffffffff-ffff-4fff-8fff-ffffffffffff";
const ROW_A = "12121212-1212-4121-8121-121212121212";
const ROW_B = "13131313-1313-4131-8131-131313131313";
const CURRENCY = "IRR";
const funding = { platformBps: 10000, sellerBps: 0, partnerBps: 0 };
const DEFAULT_PLAN = {
  planId: "99999999-9999-4999-8999-999999999999", planScope: "campaign_default", benefitId: null,
  mode: "platform", allocations: [{ allocationId: "88888888-8888-4888-8888-888888888888", partyType: "platform", partyId: null, shareBps: null }],
};

function campaign(): PreviewCampaign {
  return { id: CAMPAIGN } as unknown as PreviewCampaign;
}

function snapshotFor(benefit: CampaignContractBenefitInput): CampaignContractSnapshot {
  return {
    campaignId: CAMPAIGN, sellerPartyId: null, name: "campaign",
    effectiveFrom: "2026-01-01T00:00:00Z", effectiveTo: "2026-12-31T00:00:00Z",
    campaignRevision: 1, revisionId: null, revisionNumber: 1, contractVersion: 1,
    lifecycle: "draft", market: null, currency: CURRENCY, participationDeadline: null,
    termsFingerprint: null, createdAt: null, confirmedAt: null, publishedAt: null,
    activatedAt: null, endedAt: null, withdrawnAt: null, supersededAt: null,
    document: { currency: CURRENCY, participationDeadline: null, benefits: [benefit], fundingPlans: [DEFAULT_PLAN], limits: null },
    publishBlockers: [], activationBlockers: [], localizedNames: { "lang-en": "campaign" }, description: null,
    combinableWithCampaigns: false,
  } as unknown as CampaignContractSnapshot;
}

function forward(reward: PreviewReward): { benefit: CampaignContractBenefitInput | null; issues: ContractMapperIssue[] } {
  const issues: ContractMapperIssue[] = [];
  const benefit = mapBenefit(campaign(), reward, CURRENCY, {}, issues);
  return { benefit, issues };
}

function roundTrip(reward: PreviewReward): { reward: PreviewReward; issues: ContractMapperIssue[] } {
  const { benefit, issues } = forward(reward);
  assert.ok(benefit, `forward produced no benefit: ${JSON.stringify(issues)}`);
  assert.equal(issues.length, 0, `forward issues: ${JSON.stringify(issues)}`);
  const reversed = fromServerContractSnapshot(snapshotFor(benefit!));
  return { reward: reversed.rewards[0] as PreviewReward, issues: reversed.issues };
}

function codes(issues: ContractMapperIssue[]): string[] {
  return issues.map(issue => issue.code);
}

test("F06: percentage benefit round-trips (line-percentage, bps preserved)", () => {
  const { reward } = roundTrip({ kind: "line-percentage", id: REWARD, funding, percentageBps: 1500, capMinor: null, target: { kind: "all" } } as unknown as PreviewReward);
  assert.equal(reward.kind, "line-percentage");
  assert.equal((reward as Extract<PreviewReward, { kind: "line-percentage" }>).percentageBps, 1500);
});

test("F06: fixed per-unit benefit round-trips (line-fixed, amount + per-unit mode)", () => {
  const { reward } = roundTrip({
    kind: "line-fixed", id: REWARD, funding, amountMinor: 20000, target: { kind: "all" },
    design: { fixedMode: "per-unit", amountBasis: "per-unit" },
  } as unknown as PreviewReward);
  assert.equal(reward.kind, "line-fixed");
  const fixed = reward as Extract<PreviewReward, { kind: "line-fixed" }>;
  assert.equal(fixed.amountMinor, 20000);
  assert.equal(fixed.design?.fixedMode, "per-unit");
});

test("F06: set-price unit benefit round-trips every offer target with its special price", () => {
  const { reward } = roundTrip({
    kind: "line-target-price", id: REWARD, funding, priceMinor: 5000, target: { kind: "all" },
    design: { offerPrices: [
      { offerId: OFFER, priceMinor: 5000, currency: CURRENCY },
      { offerId: OFFER2, priceMinor: 7000, currency: CURRENCY },
    ] },
  } as unknown as PreviewReward);
  assert.equal(reward.kind, "line-target-price");
  const prices = (reward as Extract<PreviewReward, { kind: "line-target-price" }>).design?.offerPrices ?? [];
  const byId = new Map(prices.map(row => [row.offerId, row.priceMinor]));
  assert.equal(byId.get(OFFER), 5000);
  assert.equal(byId.get(OFFER2), 7000);
});

test("F06: shipping discount round-trips kind and selected methods", () => {
  const input = {
    kind: "shipping", id: REWARD, funding, mode: "percentage", percentageBps: 2000, amountMinor: null,
    targetMethods: ["post", "tipax"], design: { methodMode: "selected" },
  } as unknown as PreviewReward;
  const sent = forward(input);
  assert.equal(sent.issues.length, 0);
  assert.equal(sent.benefit?.shippingMethodScope, "selected");
  const { reward } = roundTrip(input);
  assert.equal(reward.kind, "shipping");
  const shipping = reward as Extract<PreviewReward, { kind: "shipping" }>;
  assert.equal(shipping.mode, "percentage");
  assert.equal(shipping.percentageBps, 2000);
  assert.deepEqual([...shipping.targetMethods].sort(), ["post", "tipax"]);
});

test("F06: all-authorized shipping uses the exact server discriminator, not stale selected methods", () => {
  const input = {
    kind: "shipping", id: REWARD, funding, mode: "free", percentageBps: null, amountMinor: null,
    targetMethods: ["post"], design: { methodMode: "all" },
  } as unknown as PreviewReward;
  const sent = forward(input);
  assert.deepEqual(sent.issues, []);
  assert.equal(sent.benefit?.shippingMethodScope, "all_authorized");
  assert.deepEqual(sent.benefit?.shippingMethods, []);
  const { reward, issues } = roundTrip(input);
  assert.deepEqual(issues, []);
  assert.equal(reward.kind, "shipping");
  if (reward.kind === "shipping") {
    assert.equal(reward.design?.methodMode, "all");
    assert.deepEqual(reward.targetMethods, []);
  }
});

test("F06: cashback (deferred-credit) round-trips amount and expiry", () => {
  const { reward } = roundTrip({
    kind: "deferred-credit", id: REWARD, funding, mode: "amount", amountMinor: 40000, percentageBps: null,
    destination: "wallet", design: { creditVersion: 2, creditExpiryDays: 45 },
  } as unknown as PreviewReward);
  assert.equal(reward.kind, "deferred-credit");
  const credit = reward as Extract<PreviewReward, { kind: "deferred-credit" }>;
  assert.equal(credit.mode, "amount");
  assert.equal(credit.amountMinor, 40000);
  assert.equal(credit.design?.creditExpiryDays, 45);
});

test("F06: loyalty fixed points round-trips", () => {
  const { reward } = roundTrip({
    kind: "loyalty-points", id: REWARD, funding, mode: "fixed", multiplier: 0, fixedPoints: 250,
    design: { loyaltyVersion: 2 },
  } as unknown as PreviewReward);
  assert.equal(reward.kind, "loyalty-points");
  const loyalty = reward as Extract<PreviewReward, { kind: "loyalty-points" }>;
  assert.equal(loyalty.mode, "fixed");
  assert.equal(loyalty.fixedPoints, 250);
});

test("F06: tiered quantity benefit round-trips components AND keeps the offer tier gift (never dropped)", () => {
  const tier: PreviewTierRow = {
    id: "t1", minQuantity: 1, maxQuantity: 3, minSubtotalMinor: null, maxSubtotalMinor: null,
    includeMax: true, includeMin: true, repeatEvery: null, repeatCap: null,
    percentageBps: null, fixedAmountMinor: null,
    benefits: [
      { kind: "percentage", percentageBps: 1000, amountMinor: null, giftOfferId: null, giftQty: null },
      { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: OFFER, giftQty: 2 },
    ],
  };
  const input = {
    kind: "quantity-tier", id: REWARD, funding, mode: "final", target: { kind: "all" },
    tiers: [tier], design: { tierVersion: 2, quantityPrecision: 0 },
  } as unknown as PreviewReward;
  const sent = forward(input);
  assert.deepEqual(sent.issues, []);
  assert.equal(sent.benefit?.form, "tiered");
  assert.equal(sent.benefit?.receiptMode, null);
  assert.equal(sent.benefit?.repeatStep, null);
  assert.equal(sent.benefit?.repeatCap, null);
  const { reward, issues } = roundTrip(input);
  assert.equal(issues.length, 0, JSON.stringify(issues));
  assert.equal(reward.kind, "quantity-tier");
  const tiers = (reward as Extract<PreviewReward, { kind: "quantity-tier" }>).tiers;
  assert.equal(tiers.length, 1);
  const benefits = tiers[0]!.benefits ?? [];
  const percentage = benefits.find(benefit => benefit.kind === "percentage");
  const gift = benefits.find(benefit => benefit.kind === "gift-pack");
  assert.equal(percentage?.percentageBps, 1000);
  assert.ok(gift, `tier gift was dropped: ${JSON.stringify(benefits)}`);
  assert.equal(gift!.giftOfferId, OFFER);
  assert.equal(gift!.giftQty, 2);
});

test("F06: exclusive tier bounds fail closed with explicit codes (no silent drop)", () => {
  const tier: PreviewTierRow = {
    id: "t1", minQuantity: 1, maxQuantity: 3, minSubtotalMinor: null, maxSubtotalMinor: null,
    includeMax: false, includeMin: false, repeatEvery: null, repeatCap: null,
    percentageBps: null, fixedAmountMinor: null,
    benefits: [{ kind: "percentage", percentageBps: 1000, amountMinor: null, giftOfferId: null, giftQty: null }],
  };
  const { issues } = forward({
    kind: "quantity-tier", id: REWARD, funding, mode: "final", target: { kind: "all" },
    tiers: [tier], design: { tierVersion: 2, quantityPrecision: 0 },
  } as unknown as PreviewReward);
  const found = codes(issues);
  assert.ok(found.includes("benefit.tier-lower-bound-exclusive-unsupported"), JSON.stringify(found));
  assert.ok(found.includes("benefit.tier-upper-bound-exclusive-unsupported"), JSON.stringify(found));
});

test("F06: an ambiguous legacy UI scope key without explicit matrix mode fails closed", () => {
  const { issues } = forward({
    kind: "line-target-price", id: REWARD, funding, priceMinor: 5000, target: { kind: "all" },
    design: { scopedPriceScopeKey: "scope-x", offerPrices: [{ offerId: OFFER, priceMinor: 5000, currency: CURRENCY }] },
  } as unknown as PreviewReward);
  assert.ok(codes(issues).includes("benefit.scoped-prices-unsupported"), JSON.stringify(codes(issues)));
});

test("F06: matrix prices and target IDs survive reopen with no global price or browser binding", () => {
  const sent = forward({
    kind: "line-target-price", id: REWARD, funding, priceMinor: 0, target: { kind: "offer", ids: [OFFER, OFFER2] },
    design: { scopedPriceMode: "items", scopedPriceScopeKey: "ephemeral",
      offerPrices: [{ targetId: ROW_A, offerId: OFFER, priceMinor: 5000, currency: CURRENCY },
        { targetId: ROW_B, offerId: OFFER2, priceMinor: 7000, currency: CURRENCY }] },
  } as unknown as PreviewReward);
  assert.deepEqual(sent.issues, []);
  assert.equal(sent.benefit?.setPriceScopeMode, "items");
  assert.equal(sent.benefit?.setPriceScopeBinding, null);
  const binding = "a".repeat(64);
  const restored = fromServerContractSnapshot(snapshotFor({ ...sent.benefit!, setPriceScopeBinding: binding }));
  const reward = restored.rewards[0] as Extract<PreviewReward, { kind: "line-target-price" }>;
  assert.equal(reward.priceMinor, 0);
  assert.equal(reward.design?.scopedPriceScopeKey, undefined);
  assert.equal(reward.design?.scopedPriceBinding, binding);
  const next = forward(reward);
  assert.deepEqual(next.issues, []);
  assert.deepEqual(next.benefit?.setPriceTargets, sent.benefit?.setPriceTargets);
  assert.equal(next.benefit?.setPriceScopeBinding, binding);
  const mixed = forward({ ...reward, design: { ...reward.design, bundlePrices: [{ bundleId: BUNDLE }] } } as unknown as PreviewReward);
  assert.ok(codes(mixed.issues).includes("benefit.scoped-prices-unsupported"));
});

test("F06: physical special-price cap is independent of money, with exact zero and fractional quantity", () => {
  for (const quantity of [0, 2.500001, null]) {
    const input = {
      kind: "line-target-price", id: REWARD, funding, priceMinor: 5000, target: { kind: "all" },
      design: { specialPriceQtyCap: quantity, specialPriceQtyPrecision: 6,
        offerPrices: [{ offerId: OFFER, priceMinor: 5000, currency: CURRENCY }] },
    } as unknown as PreviewReward;
    const sent = forward(input);
    assert.deepEqual(sent.issues, []);
    assert.deepEqual(sent.benefit?.caps, [{ benefitId: REWARD, unit: "quantity", capAmount: null,
      quantityAmount: quantity, quantityPrecision: 6 }]);
    const benefit = { ...sent.benefit!, caps: [...sent.benefit!.caps, { benefitId: REWARD, unit: "money", capAmount: 0 }] };
    const restored = fromServerContractSnapshot(snapshotFor(benefit));
    assert.deepEqual(restored.issues, []);
    assert.equal(restored.rewards[0]?.design?.specialPriceQtyCap, quantity);
    const issues: ContractMapperIssue[] = [];
    const mapped = mapBenefit({ ...campaign(), limitsV2: restored.limitsV2 }, restored.rewards[0]!, CURRENCY, {}, issues);
    assert.deepEqual(issues, []);
    assert.deepEqual(mapped?.caps, [benefit.caps[1], benefit.caps[0]]);
  }
});

/* ------------------------------------------------------------------ */
/* F04: gift/bundle identity and explicit reference Offer              */
/* ------------------------------------------------------------------ */

const BUNDLE_COMPONENTS = [
  { offerId: OFFER, quantity: 1, availability: "available" as const },
  { offerId: OFFER2, quantity: 1, availability: "available" as const },
];

function bundleItem(overrides: Partial<PreviewGiftItem> = {}): PreviewGiftItem {
  return {
    kind: "bundle",
    key: previewGiftBundleKey(BUNDLE, 1),
    rowId: ROW_A,
    bundleId: BUNDLE,
    bundleRevision: 1,
    referenceOfferId: OFFER2,
    components: BUNDLE_COMPONENTS.map(component => ({ ...component })),
    productTitle: "Bundle gift",
    variantLabel: null,
    sellerId: "seller-1",
    sellerName: "Seller One",
    quantity: 1,
    quantityPrecision: null,
    capability: "gift-only",
    authorization: "authorized",
    ...overrides,
  };
}

function giftReward(items: PreviewGiftItem[]): PreviewReward {
  return {
    kind: "gift-line", id: REWARD, funding, giftMode: "pack",
    triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0,
    inventoryPolicy: "reserve", target: { kind: "all" },
    design: { giftVersion: 2, giftItems: items },
  } as unknown as PreviewReward;
}

const reverseOptions = {
  bundleComponentsOf: (): { offerId: string; quantity: number; availability: "available" }[] =>
    BUNDLE_COMPONENTS.map(component => ({ ...component })),
  // Server-side identity lookups the operational controller supplies, so a reversed bundle row keeps
  // its authoritative seller/title and can be re-mapped without spurious gift-item-invalid issues.
  bundleSellerOf: () => ({ sellerId: "seller-1", sellerName: "Seller One" }),
  bundleLabelOf: () => "Bundle gift",
};

test("F04: bundle gift row carries the owner-chosen reference Offer, not the first component", () => {
  // Two distinct eligible references are present as components; OFFER2 is chosen (not components[0]=OFFER).
  const { benefit, issues } = forward(giftReward([bundleItem({ referenceOfferId: OFFER2 })]));
  assert.equal(issues.length, 0, JSON.stringify(issues));
  const row = benefit!.giftItems[0]!;
  assert.equal(row.rowKind, "bundle");
  assert.equal(row.offerId, OFFER2, "chosen reference must win over component-first derivation");
  assert.equal(row.rowId, ROW_A, "persisted row identity preserved");
  assert.equal(row.bundleId, BUNDLE);
  assert.equal(row.bundleRevision, 1);
});

test("F04: bundle gift reference and identity survive the reverse mapping verbatim", () => {
  const { benefit } = forward(giftReward([bundleItem({ referenceOfferId: OFFER2 })]));
  const reversed = fromServerContractSnapshot(snapshotFor(benefit!), reverseOptions);
  const reward = reversed.rewards[0] as Extract<PreviewReward, { kind: "gift-line" }>;
  const item = reward.design!.giftItems![0]!;
  assert.equal(item.kind, "bundle");
  assert.equal(item.referenceOfferId, OFFER2);
  assert.equal(item.rowId, ROW_A);
});

test("F04: chosen reference survives an unrelated edit on another row and a full round trip", () => {
  // Row A chooses OFFER2, row B chooses OFFER — two distinct eligible references.
  const rowA = bundleItem({ referenceOfferId: OFFER2 });
  const rowB = bundleItem({
    key: previewGiftBundleKey(BUNDLE2, 1), bundleId: BUNDLE2, rowId: ROW_B, referenceOfferId: OFFER,
  });
  const first = forward(giftReward([rowA, rowB]));
  assert.equal(first.issues.length, 0, JSON.stringify(first.issues));
  const reversed = fromServerContractSnapshot(snapshotFor(first.benefit!), reverseOptions);
  const reward = reversed.rewards[0] as Extract<PreviewReward, { kind: "gift-line" }>;
  // Unrelated edit: bump row B's quantity only.
  const edited = {
    ...reward,
    design: {
      ...reward.design!,
      giftItems: reward.design!.giftItems!.map(item =>
        item.bundleId === BUNDLE2 ? { ...item, quantity: 4 } : item),
    },
  };
  const second = forward(edited);
  assert.equal(second.issues.length, 0, JSON.stringify(second.issues));
  const rowARow = second.benefit!.giftItems.find(row => row.bundleId === BUNDLE)!;
  assert.equal(rowARow.offerId, OFFER2, "unrelated edit must not change the chosen reference");
  assert.equal(rowARow.rowId, ROW_A, "unrelated edit must not renumber the saved row");
  const rowBRow = second.benefit!.giftItems.find(row => row.bundleId === BUNDLE2)!;
  assert.equal(rowBRow.offerId, OFFER);
  assert.equal(rowBRow.quantity, 4);
});

test("F04: a bundle gift row without a chosen reference fails closed (no component-first fallback)", () => {
  const { benefit, issues } = forward(giftReward([bundleItem({ referenceOfferId: null })]));
  assert.ok(codes(issues).includes("benefit.gift-reference-offer-unresolved"), JSON.stringify(issues));
  assert.equal(benefit!.giftItems.length, 0, "unresolved row must not be silently derived");
});

test("F04: an unauthorized (non-guid) reference Offer fails closed", () => {
  const { issues } = forward(giftReward([bundleItem({ referenceOfferId: "not-a-guid" })]));
  assert.ok(codes(issues).includes("benefit.gift-reference-offer-unresolved"), JSON.stringify(issues));
});

test("F04: tier gift row identity (giftRowId) survives forward and reverse", () => {
  const tier: PreviewTierRow = {
    id: "t1", minQuantity: 1, maxQuantity: 3, minSubtotalMinor: null, maxSubtotalMinor: null,
    includeMax: true, includeMin: true, repeatEvery: null, repeatCap: null,
    percentageBps: null, fixedAmountMinor: null,
    benefits: [{ kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: OFFER, giftQty: 1, giftRowId: ROW_B }],
  };
  const { benefit, issues } = forward({
    kind: "quantity-tier", id: REWARD, funding, mode: "final", target: { kind: "all" },
    tiers: [tier], design: { tierVersion: 2, quantityPrecision: 0 },
  } as unknown as PreviewReward);
  assert.equal(issues.length, 0, JSON.stringify(issues));
  assert.equal(benefit!.tiers[0]!.gifts[0]!.rowId, ROW_B);
  const reversed = fromServerContractSnapshot(snapshotFor(benefit!));
  const reward = reversed.rewards[0] as Extract<PreviewReward, { kind: "quantity-tier" }>;
  const giftBenefit = reward.tiers[0]!.benefits.find(entry => entry.kind === "gift-pack")!;
  assert.equal(giftBenefit.giftRowId, ROW_B);
});

test("F06: two tier bundles sharing a reference Offer preserve distinct rows and quantities", () => {
  const benefit = emptyContractBenefitBase(REWARD);
  benefit.form = "tiered";
  benefit.family = null;
  benefit.tierBasis = "quantity";
  benefit.tierMode = "final";
  benefit.receiptMode = null;
  benefit.quantityPrecision = 0;
  benefit.tiers = [{
    tierId: CAMPAIGN, basis: "quantity", quantityFrom: 1, quantityTo: 3, spendFromMinor: null, spendToMinor: null,
    components: [],
    gifts: [
      { rowId: ROW_A, rowKind: "bundle", offerId: OFFER, bundleId: BUNDLE, bundleRevision: 1, quantity: 1 },
      { rowId: ROW_B, rowKind: "bundle", offerId: OFFER, bundleId: BUNDLE2, bundleRevision: 2, quantity: 3 },
    ],
    caps: [
      { capId: BUNDLE, targetKind: "gift_row", componentId: null, tierGiftId: ROW_A, unit: "count", capAmount: 0 },
      { capId: BUNDLE2, targetKind: "gift_row", componentId: null, tierGiftId: ROW_B, unit: "count", capAmount: 2 },
    ],
  }];
  const reversed = fromServerContractSnapshot(snapshotFor(benefit), reverseOptions);
  assert.deepEqual(reversed.issues, []);
  const issues: ContractMapperIssue[] = [];
  const reward = reversed.rewards[0]!;
  const mapped = mapBenefit({ ...campaign(), limitsV2: reversed.limitsV2 }, reward, CURRENCY, {}, issues);
  assert.deepEqual(issues, []);
  assert.equal(mapped?.tiers[0]?.tierId, CAMPAIGN);
  assert.deepEqual(mapped?.tiers[0]?.gifts, benefit.tiers[0]?.gifts);
  assert.deepEqual(mapped?.tiers[0]?.caps, benefit.tiers[0]?.caps);
});

test("F06: unknown benefit material never becomes an editable default", () => {
  const valid = forward({ kind: "shipping", id: REWARD, funding, mode: "free",
    percentageBps: null, amountMinor: null, targetMethods: [], design: { methodMode: "all" } } as unknown as PreviewReward).benefit!;
  for (const patch of [{ shippingDiscountKind: "unknown" }, { shippingMethodScope: "unknown" }, { receiptMode: "repeating" }]) {
    const result = fromServerContractSnapshot(snapshotFor({ ...valid, ...patch }));
    assert.ok(codes(result.issues).includes("benefit.material-unrepresentable"));
    assert.equal(result.rewards.length, 0);
  }
});

test("F06: multiple cap units cannot be silently replaced by the last cap", () => {
  const benefit = emptyContractBenefitBase(REWARD);
  benefit.percentageBps = 1000;
  benefit.caps = [
    { benefitId: REWARD, unit: "money", capAmount: 4000 },
    { benefitId: REWARD, unit: "count", capAmount: 2 },
  ];
  const result = fromServerContractSnapshot(snapshotFor(benefit));
  assert.ok(codes(result.issues).includes("benefit.multiple-caps-unrepresentable"));
  assert.equal(result.limitsV2.benefitCaps[REWARD], undefined);
});

function phase4Preview(
  reversed: ReturnType<typeof fromServerContractSnapshot>,
  extra: Partial<PreviewCampaign> = {},
): PreviewCampaign {
  return {
    id: CAMPAIGN, ownerSellerId: null, description: undefined, combinableWithCampaigns: false,
    ...reversed, authoringBlockers: reversed.issues, ...extra,
  } as unknown as PreviewCampaign;
}

function phase4Snapshot(
  benefit: CampaignContractBenefitInput,
  overrides: { snapshot?: Record<string, unknown>; document?: Record<string, unknown> } = {},
): CampaignContractSnapshot {
  const base = snapshotFor(benefit) as unknown as { document: Record<string, unknown> } & Record<string, unknown>;
  return { ...base, ...overrides.snapshot, document: { ...base.document, ...overrides.document } } as unknown as CampaignContractSnapshot;
}

test("R04: persisted contract missing default, translation, or override mapping fails closed without fabricated funding", () => {
  const benefit = forward({ kind: "line-percentage", id: REWARD, funding, percentageBps: 1500, capMinor: null, target: { kind: "all" } } as unknown as PreviewReward).benefit!;
  const missingDefault = fromServerContractSnapshot(phase4Snapshot(benefit, { document: { fundingPlans: [] } }));
  assert.ok(codes(missingDefault.issues).includes("funding.default-missing"), JSON.stringify(missingDefault.issues));
  assert.equal(missingDefault.fundingPlanV2, undefined);
  const missingDefaultForward = mapPreviewCampaignToContractDocument(phase4Preview(missingDefault), { currency: CURRENCY });
  assert.equal(missingDefaultForward.ok, false);
  assert.ok(!missingDefaultForward.ok && codes(missingDefaultForward.issues).includes("funding.default-missing"));

  const missingTranslation = fromServerContractSnapshot(phase4Snapshot(benefit, {
    snapshot: { name: "Server campaign", localizedNames: null, description: "Public copy", combinableWithCampaigns: true },
  }));
  assert.ok(codes(missingTranslation.issues).includes("profile.translation-missing"), JSON.stringify(missingTranslation.issues));
  assert.deepEqual(missingTranslation.names, {});
  assert.equal(missingTranslation.contractName, "Server campaign");
  const missingTranslationForward = mapPreviewCampaignToContractDocument(phase4Preview(missingTranslation), { currency: CURRENCY });
  assert.equal(missingTranslationForward.ok, false);
  assert.ok(!missingTranslationForward.ok && codes(missingTranslationForward.issues).includes("profile.translation-missing"));

  const overrideBase = {
    planId: "77777777-7777-4777-8777-777777777777", benefitId: REWARD, mode: "seller",
    allocations: [{ allocationId: "66666666-6666-4666-8666-666666666666", partyType: "seller", partyId: "11111111-1111-4111-8111-111111111111", shareBps: 10000 }],
  };
  for (const [patch, issueCode] of [
    [{ planScope: "benefit_override", benefitId: null }, "funding.override-benefit-missing"],
    [{ planScope: "benefit_override", benefitId: "44444444-4444-4444-8444-444444444444" }, "funding.override-benefit-unknown"],
  ] as const) {
    const broken = fromServerContractSnapshot(phase4Snapshot(benefit, { document: { fundingPlans: [DEFAULT_PLAN, { ...overrideBase, ...patch }] } }));
    assert.ok(codes(broken.issues).includes(issueCode), JSON.stringify(broken.issues));
    const blocked = mapPreviewCampaignToContractDocument(phase4Preview(broken), { currency: CURRENCY });
    assert.equal(blocked.ok, false);
    assert.ok(!blocked.ok && codes(blocked.issues).includes(issueCode));
  }
});

test("R04: persisted translations, description, combinability, and default plus override plans round-trip losslessly", () => {
  const sellerId = "11111111-1111-4111-8111-111111111111";
  const benefit = forward({ kind: "line-percentage", id: REWARD, funding, percentageBps: 1500, capMinor: null, target: { kind: "all" } } as unknown as PreviewReward).benefit!;
  const overridePlan = {
    planId: "77777777-7777-4777-8777-777777777777", planScope: "benefit_override", benefitId: benefit.benefitId, mode: "seller",
    allocations: [{ allocationId: "66666666-6666-4666-8666-666666666666", partyType: "seller", partyId: sellerId, shareBps: 10000 }],
  };
  const reversed = fromServerContractSnapshot(phase4Snapshot(benefit, {
    snapshot: {
      sellerPartyId: sellerId, name: "Server campaign", description: "Public copy", combinableWithCampaigns: true,
      localizedNames: { "fa-IR": "کمپین", "en-US": "Campaign" },
    },
    document: { fundingPlans: [DEFAULT_PLAN, overridePlan] },
  }));
  assert.deepEqual(reversed.issues, []);
  assert.equal(reversed.contractName, "Server campaign");
  assert.equal(reversed.description, "Public copy");
  assert.equal(reversed.combinableWithCampaigns, true);
  assert.deepEqual(reversed.names, { "fa-IR": "کمپین", "en-US": "Campaign" });
  assert.equal(reversed.fundingPlanV2?.mode, "platform");
  assert.equal(reversed.benefitFundingV2[benefit.benefitId]?.mode, "seller");
  const forwardPersisted = mapPreviewCampaignToContractDocument(
    phase4Preview(reversed, { limitsV2: { ...reversed.limitsV2, budget: { mode: "unlimited", capMinor: null } } }),
    { currency: CURRENCY, ownerSellerId: sellerId },
  );
  assert.equal(forwardPersisted.ok, true, JSON.stringify(codes(forwardPersisted.ok ? [] : forwardPersisted.issues)));
  assert.deepEqual(forwardPersisted.profile.names, { "fa-IR": "کمپین", "en-US": "Campaign" });
  assert.equal(forwardPersisted.profile.description, "Public copy");
  assert.equal(forwardPersisted.profile.combinableWithCampaigns, true);
  assert.equal(forwardPersisted.contractName, "Server campaign");
  const plans = forwardPersisted.document.fundingPlans;
  assert.equal(plans.find(plan => plan.planScope === "campaign_default")?.mode, "platform");
  assert.equal(plans.length, 2);
  const override = plans.find(plan => plan.planScope === "benefit_override");
  assert.equal(override?.mode, "seller");
  assert.equal(override?.allocations[0]?.partyType, "seller");
});

test("R04-02 mixed matrix preserves same bundle's distinct revisions and exact target IDs", () => {
  const sent = forward({
    kind: "line-target-price", id: REWARD, funding, priceMinor: 0, target: { kind: "offer", ids: [OFFER] },
    design: { scopedPriceMode: "items",
      offerPrices: [{ targetId: ROW_A, offerId: OFFER, priceMinor: 5000, currency: CURRENCY }],
      bundlePrices: [{ targetId: ROW_B, bundleId: BUNDLE, version: 1, priceMinor: 6000, currency: CURRENCY },
        { bundleId: BUNDLE, version: 2, priceMinor: 7000, currency: CURRENCY }] },
  } as unknown as PreviewReward);
  assert.deepEqual(sent.issues, []);
  assert.equal(sent.benefit?.setPriceTargets.length, 3);
  assert.equal(sent.benefit?.setPriceTargets[1].offerId, null);
  assert.equal(sent.benefit?.setPriceTargets[2].bundleRevision, 2);
  const binding = "b".repeat(64);
  const restored = fromServerContractSnapshot(snapshotFor({ ...sent.benefit!, setPriceScopeBinding: binding }));
  const reward = restored.rewards[0] as Extract<PreviewReward, { kind: "line-target-price" }>;
  assert.equal(reward.priceMinor, 0);
  assert.equal(reward.design?.bundlePrices?.length, 2);
  const next = forward(reward);
  assert.deepEqual(next.issues, []);
  assert.deepEqual(next.benefit?.setPriceTargets, sent.benefit?.setPriceTargets);
  const duplicate = { ...reward, design: { ...reward.design, bundlePrices: [reward.design!.bundlePrices![0], reward.design!.bundlePrices![0]] } };
  assert.ok(codes(forward(duplicate).issues).includes("benefit.scoped-prices-unsupported"));
});

test("F06 C: historical count and exact physical cap remain independent of money on reopen", () => {
  const sent = forward({ kind: "line-target-price", id: REWARD, funding, priceMinor: 5000, target: { kind: "all" },
    design: { offerPrices: [{ offerId: OFFER, priceMinor: 5000, currency: CURRENCY }],
      specialPriceQtyCap: 2.500001, specialPriceQtyPrecision: 6, specialPriceLegacyCountCap: 0 } } as unknown as PreviewReward);
  assert.deepEqual(sent.issues, []);
  const restored = fromServerContractSnapshot(snapshotFor(sent.benefit!));
  assert.deepEqual(restored.issues, []);
  assert.equal(restored.rewards[0]?.design?.specialPriceLegacyCountCap, 0);
  assert.deepEqual(forward(restored.rewards[0]!).benefit?.caps, sent.benefit?.caps);
});
