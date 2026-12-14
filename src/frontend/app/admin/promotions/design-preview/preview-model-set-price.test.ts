/** S11-A SetPrice preview model — required calculation examples and cap semantics. */
import assert from "node:assert/strict";
import test from "node:test";

import type { PreviewCartLine } from "./preview-model-cart.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import {
  PREVIEW_SET_PRICE_BUNDLES, previewBundleChoiceRange, previewBundleDefinition, previewBundleSupported,
  previewBundleSpecialPriceOutcome, previewCompleteBundleCount, previewSpecialPriceCap, previewUnitSpecialPriceOutcome,
  type PreviewBundleDefinition,
} from "./preview-model-set-price.ts";

const funding = { platformBps: 10000, sellerBps: 0, partnerBps: 0 };
const line = (offerId: string, quantity: number, unitPriceMinor: number): PreviewCartLine => ({
  id: `line-${offerId}-${quantity}`, offerId, variantId: `v-${offerId}`, categoryId: "cat", brandId: "brand",
  sellerPartyId: "seller-1", unitPriceMinor, quantity, titles: { "lang-fa": offerId, "lang-en": offerId },
});

const bundleReward = (over: Partial<Extract<PreviewReward, { kind: "bundle-price" }>> & { designBundleId?: string; cap?: number | null; repeat?: boolean; repeatCap?: number } ): PreviewReward => ({
  kind: "bundle-price", id: "sp-bundle", funding, bundleOfferIds: [], completeness: "all-of", chooseCount: null,
  priceMinor: 1_000_000,
  design: {
    bundleId: over.designBundleId ?? "bundle-required",
    ...(over.cap !== undefined ? { specialPriceQtyCap: over.cap } : {}),
    ...(over.repeat !== undefined ? { repeatEnabled: over.repeat, repeatCap: over.repeatCap } : {}),
  },
  ...over,
} as PreviewReward);

const requiredBundle: PreviewBundleDefinition = {
  id: "bundle-required", version: 1, labels: { "lang-fa": "بستهٔ آزمون", "lang-en": "Test bundle" },
  sellerPartyId: "seller-1", currency: "IRR", structure: "fixed", choiceCount: null, available: true,
  components: [
    { offerId: "A", quantity: 1, unitPriceMinor: 500_000 },
    { offerId: "B", quantity: 2, unitPriceMinor: 500_000 },
  ],
};
const catalog = [requiredBundle];

test("required example: complete bundles only, extras keep normal price", () => {
  const cases = [
    { quantities: [1, 1], bundles: 0, discount: 0 },
    { quantities: [1, 2], bundles: 1, discount: 500_000 },
    { quantities: [2, 4], bundles: 2, discount: 1_000_000 },
    { quantities: [3, 5], bundles: 2, discount: 1_000_000 },
    // Three complete bundles exist, but the authored cap of two bounds the payable benefit.
    { quantities: [3, 6], bundles: 3, discount: 1_000_000 },
  ];
  for (const entry of cases) {
    const lines = [line("A", entry.quantities[0]!, 500_000), line("B", entry.quantities[1]!, 500_000)];
    const outcome = previewBundleSpecialPriceOutcome(bundleReward({ cap: 2 }), lines, catalog);
    assert.equal(outcome.amountMinor, entry.discount, `A×${entry.quantities[0]} B×${entry.quantities[1]}`);
    assert.equal(previewCompleteBundleCount(requiredBundle, lines), entry.bundles);
    assert.ok(outcome.amountMinor >= 0);
    const eligibleSubtotal = lines.reduce((sum, item) => sum + item.unitPriceMinor * item.quantity, 0);
    assert.ok(outcome.amountMinor <= eligibleSubtotal);
  }
});

test("quantity cap limits complete bundles; cap applies to bundles not extra units", () => {
  const lines = [line("A", 3, 500_000), line("B", 6, 500_000)];
  assert.equal(previewBundleSpecialPriceOutcome(bundleReward({ cap: 1 }), lines, catalog).amountMinor, 500_000);
  assert.equal(previewBundleSpecialPriceOutcome(bundleReward({ cap: 2 }), lines, catalog).amountMinor, 1_000_000);
  assert.equal(previewBundleSpecialPriceOutcome(bundleReward({ cap: null }), lines, catalog).amountMinor, 1_500_000);
});

test("legacy one-time bundle authoring keeps an equivalent cap of one", () => {
  const lines = [line("A", 2, 500_000), line("B", 4, 500_000)];
  assert.equal(previewBundleSpecialPriceOutcome(bundleReward({}), lines, catalog).amountMinor, 500_000);
  assert.equal(previewBundleSpecialPriceOutcome(bundleReward({ repeat: true, repeatCap: 2 }), lines, catalog).amountMinor, 1_000_000);
  assert.deepEqual(previewSpecialPriceCap(bundleReward({})), { cap: 1, ambiguousLegacy: false });
});

test("incomplete bundles never receive the bundle discount", () => {
  const lines = [line("A", 1, 500_000), line("B", 1, 500_000), line("X", 10, 900_000)];
  const outcome = previewBundleSpecialPriceOutcome(bundleReward({ cap: 2 }), lines, catalog);
  assert.equal(outcome.amountMinor, 0);
  assert.ok(outcome.evidence.includes("bundle-incomplete"));
});

test("unit special price uses each offer's own price and respects the unit cap", () => {
  const reward: PreviewReward = {
    kind: "line-target-price", id: "sp-unit", funding, priceMinor: 0, target: { kind: "offer", ids: ["A", "B"] },
    design: {
      targetMode: "selected", specialPriceQtyCap: null,
      offerPrices: [
        { offerId: "A", priceMinor: 800, currentMinor: 1_000, currency: "IRR", sellerId: "seller-1" },
        { offerId: "B", priceMinor: 1_500, currentMinor: 2_000, currency: "IRR", sellerId: "seller-1" },
      ],
    },
  };
  const lines = [line("A", 3, 1_000), line("B", 2, 2_000), line("C", 5, 700)];
  assert.equal(previewUnitSpecialPriceOutcome(reward, lines).amountMinor, 3 * 200 + 2 * 500);
  const capped = { ...reward, design: { ...reward.design, specialPriceQtyCap: 4 } } as PreviewReward;
  assert.equal(previewUnitSpecialPriceOutcome(capped, lines).amountMinor, 3 * 200 + 1 * 500);
  const above = { ...reward, design: { ...reward.design, offerPrices: [{ offerId: "A", priceMinor: 1_200, currentMinor: 1_000, currency: "IRR", sellerId: "seller-1" }] } } as PreviewReward;
  const rejected = previewUnitSpecialPriceOutcome(above, [line("A", 1, 1_000)]);
  assert.equal(rejected.amountMinor, 0);
  assert.ok(rejected.evidence.includes("setprice-price-above-current"));
});

test("customer-choice bundles validate against the cheapest allowed composition", () => {
  const choice: PreviewBundleDefinition = {
    id: "bundle-choice-test", version: 1, labels: { "lang-en": "Choice" }, sellerPartyId: "seller-1",
    currency: "IRR", structure: "choice", choiceCount: 2, available: true,
    components: [
      { offerId: "A", quantity: 1, unitPriceMinor: 100 },
      { offerId: "B", quantity: 1, unitPriceMinor: 200 },
      { offerId: "C", quantity: 1, unitPriceMinor: 300 },
    ],
  };
  const choiceCatalog = [choice];
  assert.deepEqual(previewBundleChoiceRange(choice), { cheapest: 300, dearest: 500 });
  assert.equal(previewBundleSupported(choice), true);
  const lines = [line("A", 1, 100), line("B", 1, 200), line("C", 1, 300)];
  const valid = previewBundleSpecialPriceOutcome({ ...bundleReward({ designBundleId: choice.id, cap: null }), priceMinor: 250 } as PreviewReward, lines, choiceCatalog);
  assert.equal(valid.amountMinor, 50);
  assert.ok(valid.evidence.includes("bundle-choice-min-composition"));
  const invalid = previewBundleSpecialPriceOutcome({ ...bundleReward({ designBundleId: choice.id, cap: null }), priceMinor: 301 } as PreviewReward, lines, choiceCatalog);
  assert.equal(invalid.amountMinor, 0);
  assert.ok(invalid.evidence.includes("bundle-price-above-normal"));
  // Two complete choice bundles without reusing purchased units.
  const doubled = [line("A", 2, 100), line("B", 2, 200), line("C", 2, 300)];
  assert.equal(previewCompleteBundleCount(choice, doubled), 3);
});

test("the preview catalog exposes fixed and customer-choice sample bundles", () => {
  const fixed = previewBundleDefinition("bundle-combo-shared-1");
  const choice = previewBundleDefinition("bundle-choice-care-1");
  assert.ok(fixed && previewBundleSupported(fixed));
  assert.ok(choice && previewBundleSupported(choice));
  assert.equal(fixed.structure, "fixed");
  assert.equal(choice.structure, "choice");
  assert.equal(choice.choiceCount, 2);
  assert.ok(PREVIEW_SET_PRICE_BUNDLES.every((bundle) => bundle.available));
});

test("canonical common price: one price for every eligible purchased unit, cap respected, fail closed", () => {
  const selection = { selectionSetId: "01a274d3-5fd2-7000-85a9-c23b11f3638d", setRevision: 1, memberCount: 2, currency: "IRR", specialPriceMinor: 999_000 };
  const reward = {
    kind: "line-target-price", id: "sp-common", funding, priceMinor: 999_000, target: { kind: "offer", ids: [] },
    design: { targetMode: "selected", offerSelection: selection, specialPriceQtyCap: null },
  } as unknown as PreviewReward;
  const lines = [line("A", 3, 1_200_000), line("B", 1, 2_000_000), line("C", 5, 500_000)];
  const members = new Set(["A", "B"]);
  const outcome = previewUnitSpecialPriceOutcome(reward, lines, members);
  assert.equal(outcome.amountMinor, 3 * 201_000 + 1 * 1_001_000);
  assert.equal(outcome.allocations.some((row) => row.lineId.includes("-C-")), false);
  assert.ok(outcome.amountMinor <= lines.reduce((sum, item) => sum + item.unitPriceMinor * item.quantity, 0));
  const capped = { ...reward, design: { ...reward.design, specialPriceQtyCap: 2 } } as PreviewReward;
  assert.equal(previewUnitSpecialPriceOutcome(capped, lines, members).amountMinor, 2 * 201_000);
  const unresolved = previewUnitSpecialPriceOutcome(reward, lines, null);
  assert.equal(unresolved.amountMinor, 0);
  assert.ok(unresolved.evidence.includes("selection-membership-unresolved"));
  // A special price equal to or above a line's current price never increases the payable or discounts below zero.
  const high = { ...reward, priceMinor: 2_500_000 } as PreviewReward;
  assert.equal(previewUnitSpecialPriceOutcome(high, lines, members).amountMinor, 0);
});

test("canonical common price ignores legacy per-offer rows when a selection reference is present", () => {
  const reward = {
    kind: "line-target-price", id: "sp-common-legacy", funding, priceMinor: 999_000, target: { kind: "offer", ids: ["A"] },
    design: {
      targetMode: "selected", offerSelection: { selectionSetId: "01a274d3-5fd2-7000-85a9-c23b11f3638d", setRevision: 2, memberCount: 1, currency: "IRR", specialPriceMinor: 999_000 },
      offerPrices: [{ offerId: "A", priceMinor: 100, currentMinor: 1_200_000, currency: "IRR", sellerId: "seller-1" }],
    },
  } as unknown as PreviewReward;
  const outcome = previewUnitSpecialPriceOutcome(reward, [line("A", 2, 1_200_000)], new Set(["A"]));
  assert.equal(outcome.amountMinor, 2 * 201_000);
});
