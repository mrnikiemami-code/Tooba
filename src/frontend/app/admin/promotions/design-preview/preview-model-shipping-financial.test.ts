/** Shipping benefit financial guards and mixed-seller quote attribution (preview model only). */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_SHARED_FUNDING,
  previewCartFacts,
  previewCartSubtotal,
  previewCloneCampaign,
  previewComputeReward,
  previewLineTotal,
  previewNewGroup,
  previewScopeFromSelector,
  previewSimulate,
  previewSimulationIsConsistent,
  type PreviewCampaign,
  type PreviewReward,
  type PreviewRewardContext,
} from "./preview-model.ts";
import { previewCart } from "./preview-fixtures.ts";
import { campaignById, rewardById } from "./preview-model-test-support.ts";
import { PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER } from "./preview-model-rewards.ts";
import { previewEmptySelectorGroup } from "./preview-model-item-scope.ts";
import { previewMaterialTermsFingerprint } from "./preview-model-participation.ts";

type ShippingReward = Extract<PreviewReward, { kind: "shipping" }>;

function shippingReward(patch: Partial<ShippingReward> = {}): ShippingReward {
  const base = structuredClone(rewardById(campaignById("campaign-free-shipping"), "r-1")) as ShippingReward;
  return {
    ...base,
    ...patch,
    funding: patch.funding ?? base.funding,
    design: patch.design ?? base.design,
  };
}

function baseCampaign(id: string): PreviewCampaign {
  const campaign = previewCloneCampaign(campaignById("campaign-free-shipping"));
  return { ...campaign, id, version: 1, priority: 100, stacking: "stackable", exclusiveGroup: null };
}

function singleContext(shippingCostMinor: number, overrides: Partial<PreviewRewardContext> = {}): PreviewRewardContext {
  const cart = previewCart("cart-single");
  return {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor,
    facts: previewCartFacts(cart, null),
    ...overrides,
  };
}

function trueCondition(): PreviewCampaign["condition"] {
  return previewNewGroup("g-shipping", "all", [{
    kind: "predicate", id: "p-shipping", field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
  }]);
}

test("SHIPPING: free, percentage and fixed discounts are computed only over the eligible fee", () => {
  const context = singleContext(300_000);
  assert.equal(previewComputeReward(shippingReward({ mode: "free" }), context).benefitMinor, 300_000);
  assert.equal(previewComputeReward(shippingReward({ mode: "percentage", percentageBps: 5000 }), context).benefitMinor, 150_000);
  assert.equal(previewComputeReward(shippingReward({ mode: "percentage", percentageBps: 1250 }), context).benefitMinor, 37_500);
  assert.equal(previewComputeReward(shippingReward({ mode: "fixed", amountMinor: 200_000 }), context).benefitMinor, 200_000);
  assert.equal(previewComputeReward(shippingReward({ mode: "fixed", amountMinor: 500_000 }), context).benefitMinor, 300_000);

  const zeroFee = singleContext(0);
  assert.equal(previewComputeReward(shippingReward({ mode: "free" }), zeroFee).benefitMinor, 0);
  assert.equal(previewComputeReward(shippingReward({ mode: "percentage", percentageBps: 5000 }), zeroFee).benefitMinor, 0);
  assert.equal(previewComputeReward(shippingReward({ mode: "fixed", amountMinor: 200_000 }), zeroFee).benefitMinor, 0);

  const unmatched = previewComputeReward(
    shippingReward({ targetMethods: ["pickup"], design: { methodMode: "selected" } }),
    context,
  );
  assert.equal(unmatched.benefitMinor, 0);
  assert.ok(unmatched.evidence.includes("shipping-method-not-targeted"));

  // A stale/retired method identity must not collapse into the "all methods" scope.
  const stale = previewComputeReward(
    shippingReward({ targetMethods: ["legacy-retired-method"], design: { methodMode: "selected" } }),
    context,
  );
  assert.equal(stale.benefitMinor, 0);
  assert.ok(stale.evidence.includes("shipping-method-not-targeted"));
  const staleWithoutMode = previewComputeReward(
    shippingReward({ targetMethods: ["legacy-retired-method"], design: undefined }),
    context,
  );
  assert.equal(staleWithoutMode.benefitMinor, 0);
  assert.ok(staleWithoutMode.evidence.includes("shipping-method-not-targeted"));

  const emptySelected = previewComputeReward(
    shippingReward({ targetMethods: [], design: { methodMode: "selected" } }),
    context,
  );
  assert.equal(emptySelected.benefitMinor, 0);
  assert.ok(emptySelected.evidence.includes("shipping-method-not-targeted"));

  assert.equal(previewComputeReward(shippingReward({ targetMethods: [], design: { methodMode: "all" } }), context).benefitMinor, 300_000);

  for (const fee of [Number.NaN, Number.POSITIVE_INFINITY, -1]) {
    const invalid = previewComputeReward(shippingReward({ mode: "free" }), singleContext(fee));
    assert.equal(invalid.benefitMinor, 0);
    assert.ok(invalid.evidence.includes("shipping-quote-invalid"));
  }

  for (const rate of [0, -100, 10001, 123.45, Number.NaN, Number.POSITIVE_INFINITY]) {
    const invalidRate = previewComputeReward(shippingReward({ mode: "percentage", percentageBps: rate }), context);
    assert.equal(invalidRate.benefitMinor, 0);
    assert.ok(invalidRate.evidence.includes("shipping-rate-invalid"));
  }
  for (const amount of [0, -1, Number.NaN, Number.POSITIVE_INFINITY]) {
    const invalidAmount = previewComputeReward(shippingReward({ mode: "fixed", amountMinor: amount }), context);
    assert.equal(invalidAmount.benefitMinor, 0);
    assert.ok(invalidAmount.evidence.includes("shipping-amount-invalid"));
  }
});

test("SHIPPING: simulation caps stacked discounts at the fee, reconciles funding and leaves goods untouched", () => {
  const cart = previewCart("cart-single");
  const subtotal = previewCartSubtotal(cart);
  const fee = cart.shippingCostMinor;

  const fixed = baseCampaign("ship-fixed");
  fixed.priority = 100;
  fixed.rewards = [shippingReward({ id: "r-1", mode: "fixed", amountMinor: 100_000, percentageBps: null })];
  const percentage = baseCampaign("ship-percent");
  percentage.priority = 90;
  percentage.rewards = [shippingReward({ id: "r-1", mode: "percentage", percentageBps: 5000, funding: PREVIEW_SHARED_FUNDING })];

  const stacked = previewSimulate({ campaigns: [fixed, percentage], cart, couponCode: null });
  assert.equal(stacked.fired.length, 2);
  const allocated = stacked.fired.reduce((sum, row) => sum + row.benefitMinor, 0);
  assert.equal(allocated, 325_000);
  assert.equal(stacked.order.shippingBaseMinor, fee);
  assert.equal(stacked.order.shippingDiscountMinor, 325_000);
  assert.ok(stacked.order.shippingDiscountMinor <= stacked.order.shippingBaseMinor);
  assert.equal(stacked.order.lineDiscountMinor, 0);
  assert.equal(stacked.order.subtotalMinor, subtotal);
  assert.equal(stacked.order.payableMinor, subtotal + fee - 325_000);
  assert.deepEqual(stacked.lineResults.map((row) => row.discountMinor), cart.lines.map(() => 0));
  assert.deepEqual(stacked.lineResults.map((row) => row.payableMinor), cart.lines.map(previewLineTotal));
  assert.equal(stacked.funding.platformMinor + stacked.funding.sellerMinor + stacked.funding.partnerMinor, stacked.funding.benefitMinor);
  assert.equal(stacked.funding.benefitMinor, allocated);
  for (const fired of stacked.fired) {
    assert.equal(fired.funding.platformMinor + fired.funding.sellerMinor + fired.funding.partnerMinor, fired.benefitMinor);
    assert.equal(fired.payableBenefitMinor, fired.benefitMinor);
  }
  assert.equal(previewSimulationIsConsistent(stacked), true);

  const first = baseCampaign("ship-a");
  first.priority = 100;
  first.rewards = [shippingReward({ id: "r-1", mode: "fixed", amountMinor: 400_000 })];
  const second = baseCampaign("ship-b");
  second.priority = 90;
  second.rewards = [shippingReward({ id: "r-1", mode: "fixed", amountMinor: 400_000, funding: PREVIEW_FULL_PLATFORM_FUNDING })];
  const capped = previewSimulate({ campaigns: [first, second], cart, couponCode: null });
  assert.equal(capped.fired.length, 2);
  assert.equal(capped.order.shippingDiscountMinor, fee);
  assert.equal(capped.order.payableMinor, subtotal);
  assert.equal(previewSimulationIsConsistent(capped), true);

  const zeroCart = { ...cart, shippingCostMinor: 0 };
  const zeroResult = previewSimulate({ campaigns: [baseCampaign("ship-zero")], cart: zeroCart, couponCode: null });
  assert.equal(zeroResult.fired.length, 0);
  assert.equal(zeroResult.order.shippingBaseMinor, 0);
  assert.equal(zeroResult.order.shippingDiscountMinor, 0);
  assert.equal(zeroResult.order.payableMinor, subtotal);
  assert.ok(zeroResult.rejected.some((row) => row.campaignId === "ship-zero" && row.reason === "no-benefit"));
  assert.equal(previewSimulationIsConsistent(zeroResult), true);

  for (const invalidFee of [-50, Number.NaN, Number.POSITIVE_INFINITY]) {
    const invalidResult = previewSimulate({
      campaigns: [baseCampaign("ship-invalid-quote")],
      cart: { ...cart, shippingCostMinor: invalidFee },
      couponCode: null,
    });
    assert.equal(invalidResult.fired.length, 0);
    assert.equal(invalidResult.order.shippingBaseMinor, 0);
    assert.equal(invalidResult.order.shippingDiscountMinor, 0);
    assert.equal(invalidResult.order.payableMinor, subtotal);
    assert.ok(invalidResult.rejected.some((row) => row.campaignId === "ship-invalid-quote" && row.reason === "no-benefit"));
    assert.equal(previewSimulationIsConsistent(invalidResult), true);
  }
});

test("SHIPPING: mixed-seller scoped quotes fail closed instead of discounting unrelated sellers", () => {
  const cart = previewCart("cart-basket");
  const fee = cart.shippingCostMinor;
  const subtotal = previewCartSubtotal(cart);

  const sellerOwned = baseCampaign("ship-seller-owned");
  sellerOwned.ownerSellerId = "seller-1";
  const blocked = previewSimulate({ campaigns: [sellerOwned], cart, couponCode: null });
  assert.equal(blocked.fired.length, 0);
  assert.equal(blocked.order.shippingBaseMinor, fee);
  assert.equal(blocked.order.shippingDiscountMinor, 0);
  assert.equal(blocked.order.lineDiscountMinor, 0);
  assert.equal(blocked.order.payableMinor, subtotal + fee);
  const rejection = blocked.rejected.find((row) => row.campaignId === "ship-seller-owned");
  assert.ok(rejection);
  assert.equal(rejection.reason, "no-benefit");
  assert.equal(rejection.detail, PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER);
  assert.ok(blocked.evidence.some((row) => row.campaignId === "ship-seller-owned" && row.nodeId === "r-1:shipping-quote-scope"));
  assert.equal(previewSimulationIsConsistent(blocked), true);

  const sellerScoped = baseCampaign("ship-seller-scope");
  sellerScoped.scope = { sellerScoped: true, sellerIds: ["seller-1"], protectedFromOtherDiscounts: false, excludedOfferIds: [] };
  const scopeBlocked = previewSimulate({ campaigns: [sellerScoped], cart, couponCode: null });
  assert.equal(scopeBlocked.fired.length, 0);
  assert.equal(scopeBlocked.order.shippingDiscountMinor, 0);
  assert.equal(scopeBlocked.rejected.find((row) => row.campaignId === "ship-seller-scope")?.detail, PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER);

  const narrowed = baseCampaign("ship-benefit-scope");
  narrowed.benefitScope = previewScopeFromSelector({ kind: "seller", ids: ["seller-1"] });
  const narrowedBlocked = previewSimulate({ campaigns: [narrowed], cart, couponCode: null });
  assert.equal(narrowedBlocked.fired.length, 0);
  assert.equal(narrowedBlocked.order.shippingDiscountMinor, 0);
  assert.equal(narrowedBlocked.rejected.find((row) => row.campaignId === "ship-benefit-scope")?.detail, PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER);

  const contextBlocked = previewComputeReward(shippingReward(), {
    ...singleContext(fee),
    shippingSellerScope: { cartSellerIds: ["seller-1", "seller-2"], contextSellerIds: ["seller-1"] },
  });
  assert.equal(contextBlocked.benefitMinor, 0);
  assert.ok(contextBlocked.evidence.includes(PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER));
  const contextAllowed = previewComputeReward(shippingReward(), {
    ...singleContext(fee),
    shippingSellerScope: { cartSellerIds: ["seller-1", "seller-2"], contextSellerIds: ["seller-1", "seller-2"] },
  });
  assert.equal(contextAllowed.benefitMinor, fee);
  const singleSellerAllowed = previewComputeReward(shippingReward(), {
    ...singleContext(fee),
    shippingSellerScope: { cartSellerIds: ["seller-1"], contextSellerIds: ["seller-1"] },
  });
  assert.equal(singleSellerAllowed.benefitMinor, fee);

  const platform = baseCampaign("ship-platform-all");
  const allowed = previewSimulate({ campaigns: [platform], cart, couponCode: null });
  assert.equal(allowed.fired.length, 1);
  assert.equal(allowed.fired[0]!.benefitMinor, fee);
  assert.equal(allowed.order.shippingDiscountMinor, fee);
  assert.equal(allowed.order.payableMinor, subtotal);
  assert.equal(allowed.order.lineDiscountMinor, 0);
  assert.equal(previewSimulationIsConsistent(allowed), true);

  const singleCart = previewCart("cart-single");
  const sellerSingle = baseCampaign("ship-single-seller-owned");
  sellerSingle.ownerSellerId = "seller-1";
  const singleAllowed = previewSimulate({ campaigns: [sellerSingle], cart: singleCart, couponCode: null });
  assert.equal(singleAllowed.fired.length, 1);
  assert.equal(singleAllowed.order.shippingDiscountMinor, singleCart.shippingCostMinor);
  assert.equal(previewSimulationIsConsistent(singleAllowed), true);
});

test("SHIPPING: marketplace participation admits only accepted sellers and blocks unattributed mixed-seller quotes", () => {
  const condition = trueCondition();
  const itemScope = {
    mode: "direct" as const,
    direct: {
      offers: ["sample-offer-1001", "sample-offer-1009"].map((id) => ({ id, label: id, source: "reference" as const })),
      products: [],
      variants: [],
      serverSelection: null,
    },
    dynamic: previewEmptySelectorGroup(),
  };
  const reward = shippingReward({ id: "r-1" });
  const campaign = baseCampaign("ship-platform-participation");
  campaign.condition = condition;
  campaign.rewards = [reward];
  campaign.rules = [{ id: "r-1", name: "r-1", condition, rewards: [reward], itemScope }];
  campaign.activeRuleId = "r-1";
  campaign.participation = { responseDeadline: "2026-10-20T00:00:00Z" };
  const fingerprint = previewMaterialTermsFingerprint(campaign);
  campaign.participation = {
    responseDeadline: "2026-10-20T00:00:00Z",
    responses: {
      "sample-seller-health": { response: "accepted", acceptedTermsFingerprint: fingerprint },
      "sample-seller-green": { response: "declined" },
    },
  };

  const cart = {
    ...previewCart("cart-single"),
    lines: [
      {
        id: "line-health", offerId: "sample-offer-1001", variantId: "sample-variant-400",
        categoryId: "sample-category-hair", brandId: "sample-brand-avid", sellerPartyId: "sample-seller-health",
        unitPriceMinor: 249_000, quantity: 1, titles: { "lang-en": "health" },
      },
      {
        id: "line-green", offerId: "sample-offer-1009", variantId: "sample-variant-pack6",
        categoryId: "sample-category-personal", brandId: "sample-brand-bahar", sellerPartyId: "sample-seller-green",
        unitPriceMinor: 360_000, quantity: 1, titles: { "lang-en": "green" },
      },
    ],
    shippingCostMinor: 300_000,
    shippingMethod: "express",
  };
  const subtotal = previewCartSubtotal(cart);
  const result = previewSimulate({
    campaigns: [campaign],
    cart,
    couponCode: null,
    edition: "marketplace-platform",
    nowIso: "2026-11-30T12:00:00Z",
  });
  assert.equal(result.fired.length, 0);
  assert.equal(result.order.shippingBaseMinor, 300_000);
  assert.equal(result.order.shippingDiscountMinor, 0);
  assert.equal(result.order.payableMinor, subtotal + 300_000);
  assert.equal(result.rejected.find((row) => row.campaignId === "ship-platform-participation")?.detail, PREVIEW_SHIPPING_QUOTE_SCOPE_BLOCKER);
  assert.equal(previewSimulationIsConsistent(result), true);
});
