/**
 * OWNER-LIMITS-FORM-CLOSURE — partner-only funding and cross-version ranking regressions (design preview only).
 *
 * Covers the partner-only multi-partner mode (1..N unique partners at exactly 100%, no platform/seller
 * share), save/reopen and mode-switch preservation, best-of/group-exclusive ranking on actual grantable
 * capped value across legacy and v2 campaigns, and safe decline of previewFunderMaxBenefit.
 */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  previewEmptyLimits,
  previewNewGroup,
  previewSimulate,
  previewSimulationIsConsistent,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewCartLine,
  type PreviewConditionNode,
  type PreviewReward,
} from "./preview-model.ts";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewEmptySelectorGroup, type PreviewItemScope } from "./preview-model-item-scope.ts";
import {
  previewDefaultLimitsV2,
  previewInitialFunderRemaining,
  previewUpsertFunderLimit,
  type PreviewLimitsV2,
} from "./preview-limits-model.ts";
import {
  previewEffectiveFunding,
  previewFundingAllocation,
  previewFundingContextOf,
  previewNewFundingPlanV2,
  previewSplitPartnerMinor,
  previewValidateFundingPlan,
  type PreviewFundingPlanV2,
} from "./preview-funding-model.ts";
import { previewSettleAward } from "./preview-simulation-settle.ts";
import { previewFunderMaxBenefit } from "./preview-simulation-funder.ts";

/* ————————————————————— shared fixture helpers ————————————————————— */

const unlimitedLimits = (): PreviewLimitsV2 => ({ ...previewDefaultLimitsV2(), budget: { mode: "unlimited", capMinor: null } });

function trueCondition(id: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [
    { kind: "predicate", id: `p-${id}`, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null } },
  ]);
}

const directScope = (...offerIds: string[]): PreviewItemScope => ({
  mode: "direct",
  direct: { offers: offerIds.map((id) => ({ id, label: id, source: "reference" as const })), products: [], variants: [], serverSelection: null },
  dynamic: previewEmptySelectorGroup(),
});

function campaignWith(
  id: string,
  rewards: PreviewReward[],
  patch: Partial<PreviewCampaign> = {},
  offers: string[] = ["offer-1"],
): PreviewCampaign {
  const base = previewTemplateSeed("P01", id)!;
  const condition = trueCondition(id);
  const rule = { id: `${id}-r1`, name: `${id}-r1`, condition, rewards, itemScope: directScope(...offers) };
  return {
    ...base,
    id,
    version: 1,
    status: "active",
    priority: 100,
    stacking: "stackable",
    exclusiveGroup: null,
    currencyCode: "IRR",
    validFrom: "2026-01-01T00:00:00Z",
    validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto",
    couponCode: null,
    ownerSellerId: "seller-1",
    scope: undefined,
    qualifyingScope: undefined,
    benefitScope: undefined,
    targetCustomers: undefined,
    limitsV2: unlimitedLimits(),
    rules: [rule],
    activeRuleId: rule.id,
    condition,
    rewards,
    ...patch,
  };
}

const line = (id: string, offerId: string, unitPriceMinor: number, quantity = 1, seller = "seller-1"): PreviewCartLine => ({
  id, offerId, variantId: `variant-${id}`, categoryId: "cat-general", brandId: "brand-general",
  sellerPartyId: seller, unitPriceMinor, quantity, titles: { "lang-en": id },
});
const cartOf = (lines: PreviewCartLine[], shippingCostMinor = 0): PreviewCartFixture => ({ ...previewCart("cart-single"), lines, shippingCostMinor });
const run = (campaign: PreviewCampaign, cart: PreviewCartFixture) =>
  previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store" });

const pctReward = (id: string, percentageBps: number, capMinor: number | null = null): PreviewReward =>
  ({ id, kind: "line-percentage", percentageBps, capMinor, target: { kind: "all" }, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING } }) as PreviewReward;

const partnerPlan = (rows: Array<{ id: string; bps: number; raw: string }>): PreviewFundingPlanV2 => ({
  version: 2,
  mode: "partner",
  allocations: rows.map((row, index) => previewFundingAllocation(index + 1, "partner", row.id, row.bps, row.raw)),
});

/* ————————————————————— partner-only multi-partner funding mode ————————————————————— */

test("WITNESS partner-only mode validates 1..N unique partners at exactly 100% without platform/seller funding", () => {
  const ctx = previewFundingContextOf("marketplace-platform", "seller-1");
  const two = partnerPlan([{ id: "partner-alpha", bps: 6_000, raw: "60" }, { id: "partner-beta", bps: 4_000, raw: "40" }]);
  const twoCheck = previewValidateFundingPlan(two, ctx);
  assert.equal(twoCheck.ok, true);
  assert.equal(twoCheck.totalBps, 10_000);
  assert.deepEqual(twoCheck.issues, []);

  const effective = previewEffectiveFunding({ fundingPlanV2: two, benefitId: "r" }, ctx, { platformBps: 10_000, sellerBps: 0, partnerBps: 0 });
  assert.equal(effective.ok, true);
  assert.equal(effective.source, "campaign-default");
  assert.deepEqual(effective.split, { platformBps: 0, sellerBps: 0, partnerBps: 10_000 }, "no platform or seller share in partner-only mode");
  assert.deepEqual(effective.partners, [{ partnerId: "partner-alpha", bps: 6_000 }, { partnerId: "partner-beta", bps: 4_000 }]);
  const split = previewSplitPartnerMinor(100_001, effective.partners);
  assert.equal(split.reconciled, true);
  assert.deepEqual(split.rows.map((row) => [row.partnerId, row.amountMinor]), [["partner-alpha", 60_001], ["partner-beta", 40_000]]);

  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const sim = run(campaignWith("c-partner", [pctReward("r", 1_000)], { fundingPlanV2: two }), cart);
  assert.equal(sim.fired.length, 1);
  const fired = sim.fired[0]!;
  assert.equal(fired.benefitMinor, 10_000);
  assert.deepEqual(fired.funding, { platformMinor: 0, sellerMinor: 0, partnerMinor: 10_000 });
  assert.deepEqual(fired.partnerAttribution?.map((item) => [item.partnerId, item.amountMinor]), [["partner-alpha", 6_000], ["partner-beta", 4_000]]);
  assert.equal(fired.partnerFundingReconciled, true);
  assert.deepEqual(sim.funding, { platformMinor: 0, sellerMinor: 0, partnerMinor: 10_000, benefitMinor: 10_000 });
  assert.equal(previewSimulationIsConsistent(sim), true);

  const three = partnerPlan([
    { id: "partner-alpha", bps: 5_000, raw: "50" },
    { id: "partner-beta", bps: 3_000, raw: "30" },
    { id: "partner-gamma", bps: 2_000, raw: "20" },
  ]);
  const threeCheck = previewValidateFundingPlan(three, ctx);
  assert.equal(threeCheck.ok, true);
  assert.equal(threeCheck.totalBps, 10_000);
  assert.equal(three.allocations.length, 3);

  const duplicate = partnerPlan([{ id: "partner-alpha", bps: 6_000, raw: "60" }, { id: "partner-alpha", bps: 4_000, raw: "40" }]);
  const duplicateCheck = previewValidateFundingPlan(duplicate, ctx);
  assert.equal(duplicateCheck.ok, false);
  assert.deepEqual(duplicateCheck.issues.map((issue) => issue.code), ["funding-duplicate-identity"]);

  const tooLow = partnerPlan([{ id: "partner-alpha", bps: 6_000, raw: "60" }]);
  assert.equal(previewValidateFundingPlan(tooLow, ctx).ok, false);
  assert.ok(previewValidateFundingPlan(tooLow, ctx).issues.some((issue) => issue.code === "funding-total"));

  const tooHigh = partnerPlan([{ id: "partner-alpha", bps: 6_000, raw: "60" }, { id: "partner-beta", bps: 5_000, raw: "50" }]);
  const tooHighCheck = previewValidateFundingPlan(tooHigh, ctx);
  assert.equal(tooHighCheck.ok, false);
  assert.ok(tooHighCheck.issues.some((issue) => issue.code === "funding-total"));

  const mixedRole: PreviewFundingPlanV2 = {
    version: 2,
    mode: "partner",
    allocations: [
      previewFundingAllocation(1, "partner", "partner-alpha", 10_000, "100"),
      previewFundingAllocation(2, "platform", "platform", 0, "0"),
    ],
  };
  const mixedRoleCheck = previewValidateFundingPlan(mixedRole, ctx);
  assert.equal(mixedRoleCheck.ok, false);
  assert.ok(mixedRoleCheck.issues.some((issue) => issue.code === "funding-role-mismatch"));

  const shared = previewNewFundingPlanV2("shared", ctx, 1, two.allocations);
  assert.deepEqual(shared.allocations.map((row) => row.partyType), ["platform", "seller", "partner", "partner"]);
  assert.deepEqual(
    shared.allocations.filter((row) => row.partyType === "partner").map((row) => [row.partyId, row.shareBps, row.shareRaw]),
    [["partner-alpha", 6_000, "60"], ["partner-beta", 4_000, "40"]],
    "mode switch preserves partner shares",
  );
  const back = previewNewFundingPlanV2("partner", ctx, 1, shared.allocations);
  assert.equal(back.mode, "partner");
  assert.deepEqual(back.allocations.map((row) => [row.id, row.partyId, row.shareBps]), [
    ["fund-1-partner", "partner-alpha", 6_000],
    ["fund-2-partner", "partner-beta", 4_000],
  ]);
  const backCheck = previewValidateFundingPlan(back, ctx);
  assert.equal(backCheck.ok, true);
  assert.equal(backCheck.totalBps, 10_000);

  const reopened = JSON.parse(JSON.stringify(two)) as PreviewFundingPlanV2;
  assert.deepEqual(reopened, two, "save/reopen preserves partner rows");
  assert.equal(previewValidateFundingPlan(reopened, ctx).ok, true);
});

/* ————————————————————— mixed legacy/v2 ranking and funder-max decline ————————————————————— */

test("WITNESS best-of and group-exclusive compare actual grantable capped value across legacy and v2", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const legacyOf = (stacking: PreviewCampaign["stacking"], group: string | null) => campaignWith("legacy", [pctReward("legacy-r", 1_000)], {
    stacking, exclusiveGroup: group, limitsV2: undefined, limits: previewEmptyLimits(), finalLimits: undefined,
  });
  const v2Of = (stacking: PreviewCampaign["stacking"], group: string | null) => campaignWith("v2", [pctReward("v2-r", 2_000)], {
    stacking, exclusiveGroup: group, limitsV2: { ...unlimitedLimits(), maxMonetaryPerOrderMinor: 5_000 },
  });

  const bestOf = previewSimulate({ campaigns: [legacyOf("best-of", null), v2Of("best-of", null)], cart, couponCode: null, edition: "single-store" });
  assert.deepEqual(bestOf.fired.map((row) => [row.campaignId, row.benefitMinor]), [["legacy", 10_000]]);
  assert.ok(bestOf.rejected.some((row) => row.campaignId === "v2" && row.reason === "best-of-lost" && row.detail === "legacy"));
  assert.equal(previewSimulationIsConsistent(bestOf), true);

  const group = previewSimulate({ campaigns: [legacyOf("group-exclusive", "grp"), v2Of("group-exclusive", "grp")], cart, couponCode: null, edition: "single-store" });
  assert.deepEqual(group.fired.map((row) => [row.campaignId, row.benefitMinor]), [["legacy", 10_000]]);
  assert.ok(group.rejected.some((row) => row.campaignId === "v2" && row.reason === "exclusive-lost" && row.detail === "legacy"));
  assert.equal(previewSimulationIsConsistent(group), true);
});

test("WITNESS previewFunderMaxBenefit returns the exact maximal partner award or safely declines", () => {
  const cartLine = line("l1", "offer-1", 1_000_000, 1);
  const settlePartner = (benefit: number) => previewSettleAward({
    benefit,
    allocations: [{ lineId: cartLine.id, amountMinor: benefit }],
    affectsPayable: true,
    fundingSplit: { platformMinor: 0, sellerMinor: 0, partnerMinor: 10_000 },
    partners: [{ partnerId: "partner-alpha", bps: 10_000 }],
    lines: [cartLine],
    lineDiscounts: new Map(),
    minPriceFloorMinor: null,
  });

  const cappedRemaining = previewInitialFunderRemaining(previewUpsertFunderLimit(unlimitedLimits(), "partner", "partner-alpha", 150_000));
  const capped = previewFunderMaxBenefit(cappedRemaining, 400_000, settlePartner);
  assert.ok(capped, "a positive partner grant fits 150,000");
  assert.equal(capped!.benefit, 150_000, "exact maximal award equals the partner cap");
  assert.deepEqual(capped!.funding, { platformMinor: 0, sellerMinor: 0, partnerMinor: 150_000 });
  assert.deepEqual(capped!.partnerSplit?.rows.map((row) => [row.partnerId, row.amountMinor]), [["partner-alpha", 150_000]]);

  const zeroPartner = previewInitialFunderRemaining(previewUpsertFunderLimit(unlimitedLimits(), "partner", "partner-alpha", 0));
  assert.equal(previewFunderMaxBenefit(zeroPartner, 400_000, settlePartner), null, "zero partner cap grants nothing");

  const settlePlatform = (benefit: number) => previewSettleAward({
    benefit,
    allocations: [{ lineId: cartLine.id, amountMinor: benefit }],
    affectsPayable: true,
    fundingSplit: { platformMinor: 10_000, sellerMinor: 0, partnerMinor: 0 },
    partners: [],
    lines: [cartLine],
    lineDiscounts: new Map(),
    minPriceFloorMinor: null,
  });
  const zeroPlatform = previewInitialFunderRemaining(previewUpsertFunderLimit(unlimitedLimits(), "platform", null, 0));
  assert.equal(previewFunderMaxBenefit(zeroPlatform, 1_000, settlePlatform), null, "zero platform cap grants nothing");

  const settleNoPartners = (benefit: number) => previewSettleAward({
    benefit,
    allocations: [{ lineId: cartLine.id, amountMinor: benefit }],
    affectsPayable: true,
    fundingSplit: { platformMinor: 0, sellerMinor: 0, partnerMinor: 10_000 },
    partners: [],
    lines: [cartLine],
    lineDiscounts: new Map(),
    minPriceFloorMinor: null,
  });
  assert.equal(
    previewFunderMaxBenefit(cappedRemaining, 400_000, settleNoPartners), null,
    "a partner cap with no resolved partner shares safely declines instead of guessing",
  );
});
