/** TOOBA OWNER-PARTICIPATION-FUNDING-FINAL — deterministic pure funding model tests. */

import assert from "node:assert/strict";
import test from "node:test";

import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import {
  PREVIEW_FULL_PLATFORM_FUNDING, previewNewGroup, previewSimulate, previewSimulationIsConsistent,
  type PreviewCampaign, type PreviewReward,
} from "./preview-model.ts";
import { previewFiredFundingByParty, previewSimulatedFundingByParty } from "./preview-model-simulation.ts";
import type { PreviewCartFixture, PreviewCartLine } from "./preview-model-cart.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import { previewEmptyItemScope, previewEmptySelectorGroup } from "./preview-model-item-scope.ts";
import { previewNewTierRow, type PreviewTierRow } from "./preview-model-tiers.ts";
import { previewSplitFunding } from "./preview-model-money.ts";
import type { PreviewRewardDesign } from "./preview-model-rewards.ts";
import {
  previewAttributeSellerMinor, previewEffectiveFunding, previewFundingAllocation, previewFundingAllowedModes,
  previewFundingContextOf, previewFundingModeParty, previewFundingPlanSettled, previewFundingSplitOfPlan,
  previewFundingPartnerBreakdown, previewSplitPartnerMinor,
  previewGiftRowsBlocking, previewGiftValuationRows, previewGiftValueOf, previewLegacyPlanMode,
  previewNewFundingPlanV2, previewParseShareBps, previewPruneFundingV2, previewRewardWithEffectiveFunding,
  previewSelectablePartners, previewValidateFundingPlan,
  type PreviewFundingAllocationV2, type PreviewFundingPlanV2,
} from "./preview-funding-model.ts";
import { previewMaterialTermsFingerprint } from "./preview-model-participation.ts";

/* ————————————————————— fixtures ————————————————————— */

const platformContext = previewFundingContextOf("marketplace-platform", null);
const sellerContext = previewFundingContextOf("marketplace-seller", "seller-1", false);
const storeContext = previewFundingContextOf("single-store", null);

function plan(mode: PreviewFundingPlanV2["mode"], rows: PreviewFundingAllocationV2[]): PreviewFundingPlanV2 {
  return { version: 2, mode, allocations: rows };
}

function row(serial: number, partyType: PreviewFundingAllocationV2["partyType"], partyId: string | null, bps: number | null, raw: string | null = null): PreviewFundingAllocationV2 {
  return previewFundingAllocation(serial, partyType, partyId, bps, raw);
}

function codes(planInput: PreviewFundingPlanV2 | null | undefined, context = platformContext): string[] {
  return previewValidateFundingPlan(planInput, context).issues.map((issue) => issue.code);
}

function allScope(): PreviewItemScope {
  return { mode: "all", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
}

function trueCondition(id: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [{
    kind: "predicate", id: `p-${id}`, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
  }]);
}

function linePct(id: string, bps: number, extra: Partial<PreviewReward> = {}): PreviewReward {
  return {
    id, kind: "line-percentage", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, percentageBps: bps, capMinor: null, target: { kind: "all" },
    ...extra,
  } as PreviewReward;
}

/**
 * Behavior tests use an explicit seller-owned campaign: platform-owned campaigns require accepted
 * seller participation, which the funding tests do not exercise.
 */
function campaignWith(rules: Array<{ id: string; rewards: PreviewReward[]; itemScope?: PreviewItemScope }>, patch: Partial<PreviewCampaign> = {}): PreviewCampaign {
  const base = previewTemplateSeed("P01", "funding-model-test")!;
  const built = rules.map((rule) => ({ id: rule.id, name: rule.id, condition: trueCondition(rule.id), rewards: rule.rewards, itemScope: rule.itemScope ?? previewEmptyItemScope() }));
  return {
    ...base,
    status: "active", stacking: "stackable", currencyCode: "IRR", validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: "seller-1", scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: built, activeRuleId: built[0]?.id ?? "", condition: built[0]?.condition ?? previewNewGroup("g-empty"),
    rewards: built[0]?.rewards ?? [], ...patch,
  };
}

/**
 * A platform-owned campaign is admitted only for sellers that explicitly accepted the current
 * material terms; the fingerprint is computed from the campaign after it exists.
 */
function platformCampaignWith(
  rules: Array<{ id: string; rewards: PreviewReward[]; itemScope?: PreviewItemScope }>,
  acceptedSellers: string[],
  patch: Partial<PreviewCampaign> = {},
): PreviewCampaign {
  const base = campaignWith(rules, {
    ownerSellerId: null,
    participation: { responseDeadline: "2026-12-19T00:00:00Z" },
    ...patch,
  });
  // The accepted fingerprint must match the fingerprint the simulator recomputes for this campaign.
  const fingerprint = previewMaterialTermsFingerprint(base);
  return {
    ...base,
    participation: {
      ...base.participation!,
      responses: Object.fromEntries(acceptedSellers.map((sellerId) => [sellerId, { response: "accepted" as const, acceptedTermsFingerprint: fingerprint }])),
    },
  };
}

function cartLine(id: string, offerId: string, price: number, seller: string, quantity = 1): PreviewCartLine {
  return {
    id, offerId, variantId: `variant-${offerId}`, categoryId: "cat-general", brandId: "brand-general",
    sellerPartyId: seller, unitPriceMinor: price, quantity, titles: { "lang-en": offerId },
  };
}

function cartOf(lines: PreviewCartLine[]): PreviewCartFixture {
  return { ...previewCart("cart-funding"), lines, shippingCostMinor: 0 };
}

/* ————————————————————— bps parsing boundaries ————————————————————— */

test("FUNDING parse: exact bps at boundaries, malformed preserved, never coerced", () => {
  assert.deepEqual(previewParseShareBps("0"), { bps: 0, code: null });
  assert.deepEqual(previewParseShareBps("0.01"), { bps: 1, code: null });
  assert.deepEqual(previewParseShareBps("99.99"), { bps: 9999, code: null });
  assert.deepEqual(previewParseShareBps("100"), { bps: 10_000, code: null });
  assert.deepEqual(previewParseShareBps("100.00"), { bps: 10_000, code: null });
  assert.deepEqual(previewParseShareBps("100.01"), { bps: null, code: "funding-share-over" });
  assert.deepEqual(previewParseShareBps("101"), { bps: null, code: "funding-share-over" });
  // No silent rounding of a third decimal, a mangled shape or a localized grouping.
  for (const bad of ["33.333", "-5", "abc", "1e3", "NaN", "Infinity", "1,000", "25%", ".5", "5."]) {
    const parsed = previewParseShareBps(bad);
    assert.equal(parsed.bps, null, `raw ${bad} must not produce bps`);
    assert.notEqual(parsed.code, null, `raw ${bad} must report an issue code`);
  }
  assert.equal(previewParseShareBps("").code, "funding-share-empty");
  assert.equal(previewParseShareBps("   ").code, "funding-share-empty");
  assert.equal(previewParseShareBps(null).code, "funding-share-empty");
  // Persian/Arabic digit raw is not an accepted exact percent and stays blocking.
  assert.equal(previewParseShareBps("۲۵").bps, null);
  // An over-precise number never becomes a safe integer by rounding.
  assert.deepEqual(previewParseShareBps("0.001"), { bps: null, code: "funding-share-invalid" });
});

/* ————————————————————— single-party and shared plans ————————————————————— */

test("FUNDING new plan: single-party is locked 100%, shared starts blank without fabricated ratios", () => {
  const platformPlan = previewNewFundingPlanV2("platform", platformContext);
  assert.equal(platformPlan.allocations.length, 1);
  assert.equal(platformPlan.allocations[0]!.shareBps, 10_000);
  assert.equal(platformPlan.allocations[0]!.partyType, "platform");
  assert.deepEqual(codes(platformPlan), []);
  assert.deepEqual(previewFundingSplitOfPlan(platformPlan), { platformBps: 10_000, sellerBps: 0, partnerBps: 0 });

  const sellerPlan = previewNewFundingPlanV2("seller", sellerContext, 5);
  assert.equal(sellerPlan.allocations[0]!.partyType, "seller");
  assert.equal(sellerPlan.allocations[0]!.partyId, "seller-1");
  assert.equal(sellerPlan.allocations[0]!.id, "fund-5-seller");
  assert.deepEqual(codes(sellerPlan, sellerContext), []);

  const shared = previewNewFundingPlanV2("shared", platformContext, 3);
  assert.deepEqual(shared.allocations.map((item) => [item.partyType, item.shareBps, item.shareRaw]), [["platform", null, null], ["seller", null, null]]);
  // Blank rows are not silent zeros; they report empty shares and an unfinished total.
  assert.ok(codes(shared).includes("funding-share-empty"));
  assert.equal(previewFundingPlanSettled(shared, platformContext), false);

  // Shared in a standalone store starts platform + partner (a store never funds a seller).
  const storeShared = previewNewFundingPlanV2("shared", storeContext);
  assert.deepEqual(storeShared.allocations.map((item) => item.partyType), ["platform", "partner"]);
  // Partner mode begins empty: the partner is never auto-approved or guessed.
  const partnerPlan = previewNewFundingPlanV2("partner", platformContext);
  assert.equal(partnerPlan.allocations[0]!.partyId, null);
  assert.ok(codes(partnerPlan).includes("funding-unknown-party"));
});

test("FUNDING modes: allowed set is derived from edition and authorization, never free choice", () => {
  assert.deepEqual(previewFundingAllowedModes(platformContext), ["platform", "seller", "partner", "shared"]);
  assert.deepEqual(previewFundingAllowedModes(storeContext), ["platform", "partner", "shared"]);
  assert.deepEqual(previewFundingAllowedModes(sellerContext), ["seller"]);
  assert.deepEqual(previewFundingAllowedModes(previewFundingContextOf("marketplace-seller", "seller-1", true)), ["platform", "seller", "partner", "shared"]);
  // A standalone store cannot select seller mode and gets a localized-driven seller-unavailable code.
  assert.ok(codes(previewNewFundingPlanV2("seller", storeContext), storeContext).includes("funding-seller-unavailable"));
  // An unauthorized seller-owned campaign cannot bind platform or partner money.
  assert.ok(codes(previewNewFundingPlanV2("platform", sellerContext), sellerContext).includes("funding-unauthorized"));
  assert.equal(previewFundingModeParty("seller", sellerContext)?.partyId, "seller-1");
  assert.equal(previewFundingModeParty("shared", platformContext), null);
});

/* ————————————————————— exact total and identity rules ————————————————————— */

test("FUNDING validate: exact 100%, duplicates, malformed and zero rows are all rejected", () => {
  const exact = plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 4_000)]);
  assert.deepEqual(codes(exact), []);
  assert.equal(previewFundingPlanSettled(exact, platformContext), true);
  assert.deepEqual(previewFundingSplitOfPlan(exact), { platformBps: 6_000, sellerBps: 4_000, partnerBps: 0 });

  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 3_900)])).includes("funding-total"));
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 4_001)])).includes("funding-total"));
  // One active row in shared mode is rejected; a single-party mode with two rows is rejected too.
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 10_000), row(2, "seller", "seller-1", 0)])).includes("funding-single-active"));
  assert.ok(codes(plan("platform", [row(1, "platform", "platform", 5_000), row(2, "platform", "platform", 5_000)])).includes("funding-duplicate-identity"));
  // role mismatch: shared is the only mode that may mix party types
  assert.ok(codes(plan("platform", [row(1, "seller", "seller-1", 10_000)])).includes("funding-role-mismatch"));
  // duplicate role in shared (two platform rows) fails even with distinct ids
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 5_000), row(2, "platform", "platform", 5_000)])).includes("funding-duplicate-role"));
  // malformed raw stays blocking and is never replaced by zero
  const malformed = plan("shared", [row(1, "platform", "platform", null, "sixty"), row(2, "seller", "seller-1", 4_000)]);
  assert.ok(codes(malformed).includes("funding-share-invalid"));
  const negative = plan("shared", [row(1, "platform", "platform", null, "-60"), row(2, "seller", "seller-1", 4_000)]);
  assert.ok(codes(negative).includes("funding-share-negative"));
  const over = plan("shared", [row(1, "platform", "platform", 12_000), row(2, "seller", "seller-1", 0)]);
  assert.ok(codes(over).includes("funding-share-over"));
  // NaN / Infinity / fractional internal values are rejected even if they bypass raw text.
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", Number.NaN), row(2, "seller", "seller-1", 10_000)])).includes("funding-share-invalid"));
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", Number.POSITIVE_INFINITY), row(2, "seller", "seller-1", 0)])).includes("funding-share-invalid"));
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 5_000.5), row(2, "seller", "seller-1", 4_999.5)])).includes("funding-share-integer"));
  // empty and unknown plans are explicit, never default-to-platform
  assert.deepEqual(codes(undefined), ["funding-plan-missing"]);
  assert.deepEqual(codes(null), ["funding-plan-missing"]);
  assert.ok(codes(plan("shared", [] as PreviewFundingAllocationV2[])).includes("funding-zero"));
});

/* ————————————————————— partner reference and authorization ————————————————————— */

test("FUNDING shared seller row is a derived role: an unbound seller stays valid, a blank partner never does", () => {
  // Platform broadcast: the seller share belongs to the selling seller of applicable lines, not a
  // manually picked identity, so an empty seller party is a settled, fundable plan.
  const derivedSeller = plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", null, 4_000)]);
  assert.deepEqual(codes(derivedSeller), []);
  assert.equal(previewFundingPlanSettled(derivedSeller, platformContext), true);
  assert.deepEqual(previewFundingSplitOfPlan(derivedSeller), { platformBps: 6_000, sellerBps: 4_000, partnerBps: 0 });
  // Single-party seller mode still requires naming the party: an empty seller is not a silent 100%.
  assert.ok(codes(plan("seller", [row(1, "seller", null, 10_000)]), platformContext).includes("funding-unknown-party"));
  // A blank partner row is never treated as a derived party; it must be an explicit reference.
  assert.ok(codes(plan("shared", [row(1, "platform", "platform", 6_000), row(2, "partner", null, 4_000)])).includes("funding-unknown-party"));
});

test("FUNDING partners: registered active identity only; no per-campaign approval; multi-partner authoring allowed (settlement still fail-closed)", () => {
  const registered = plan("partner", [row(1, "partner", "partner-alpha", 10_000)]);
  assert.deepEqual(codes(registered), []);
  // Beta is an ACTIVE registered sample: selection assumes the pre-established relationship, so no
  // campaign-level approval/expiry error is ever produced (the fake fixture gate is gone).
  const activeBeta = plan("partner", [row(1, "partner", "partner-beta", 10_000)]);
  assert.deepEqual(codes(activeBeta), []);
  assert.equal(codes(activeBeta).includes("funding-agreement-required"), false);
  // An inactive registered identity is filtered from new selection and blocked explicitly as inactive.
  const inactive = plan("partner", [row(1, "partner", "partner-zeta", 10_000)]);
  assert.ok(codes(inactive).includes("funding-partner-inactive"));
  assert.equal(codes(inactive).includes("funding-agreement-required"), false);
  // `previewSelectablePartners` never offers an ineligible identity for a new pick.
  const selectable = previewSelectablePartners().map((item) => item.id);
  assert.equal(selectable.includes("partner-zeta"), false);
  assert.equal(selectable.includes("partner-beta"), true);
  const unknown = plan("partner", [row(1, "partner", "partner-free-text", 10_000)]);
  assert.ok(codes(unknown).includes("funding-unknown-party"));

  // OWNER-FUNDING-FORM-MULTI-PARTNER: design-preview authoring/simulation now supports MULTIPLE
  // distinct approved partners (A/B/C). This legitimately supersedes the previous single-partner
  // "funding-multi-partner-unsupported" assertion: this preview never settles money, and
  // `settlementSupportsMultiplePartners` remains false, so no real settlement readiness is claimed.
  const twoPartners = plan("shared", [row(1, "partner", "partner-gamma", 6_000), row(2, "partner", "partner-delta", 4_000)]);
  assert.deepEqual(codes(twoPartners), []);
  // Distinct partner ids are required: a repeated partner id fails even at zero/blank share.
  const duplicatePartner = plan("shared", [row(1, "partner", "partner-gamma", 6_000), row(2, "partner", "partner-gamma", 4_000)]);
  assert.ok(codes(duplicatePartner).includes("funding-duplicate-identity"));
  // A repeated partner id is prohibited even when the duplicate share is zero.
  const duplicateAtZero = plan("shared", [row(1, "partner", "partner-gamma", 10_000), row(2, "partner", "partner-gamma", 0)]);
  assert.ok(codes(duplicateAtZero).includes("funding-duplicate-identity"));
  // Platform and seller remain single dimensions (one row each); distinct partners are uncapped.
  const twoPlatforms = plan("shared", [row(1, "platform", "platform", 3_000), row(2, "platform", "platform", 3_000), row(3, "partner", "partner-gamma", 4_000)]);
  assert.ok(codes(twoPlatforms).includes("funding-duplicate-role"));
  const combined = plan("shared", [
    row(1, "platform", "platform", 3_000), row(2, "seller", "seller-1", 2_000),
    row(3, "partner", "partner-gamma", 2_000), row(4, "partner", "partner-delta", 1_500), row(5, "partner", "partner-epsilon", 1_500),
  ]);
  assert.deepEqual(codes(combined), []);
  // A seller may not bind another seller's identity without authorization.
  const otherSeller = plan("seller", [row(1, "seller", "seller-2", 10_000)]);
  assert.ok(codes(otherSeller, sellerContext).includes("funding-unauthorized"));
});

test("FUNDING partner-only shared split: per-partner breakdown and exact largest-remainder allocation", () => {
  const partnerOnly = plan("shared", [row(1, "partner", "partner-gamma", 6_000), row(2, "partner", "partner-delta", 4_000)]);
  assert.deepEqual(codes(partnerOnly), []);
  assert.deepEqual(previewFundingSplitOfPlan(partnerOnly), { platformBps: 0, sellerBps: 0, partnerBps: 10_000 });
  assert.deepEqual(previewFundingPartnerBreakdown(partnerOnly), [
    { partnerId: "partner-gamma", bps: 6_000 }, { partnerId: "partner-delta", bps: 4_000 },
  ]);
  // Odd minor-unit total must reconcile exactly to partnerMinor (100001 → 60001 + 40000).
  const split = previewSplitPartnerMinor(100_001, previewFundingPartnerBreakdown(partnerOnly));
  assert.equal(split.reconciled, true);
  assert.deepEqual(split.rows.map((item) => item.amountMinor), [60_001, 40_000]);
  assert.equal(split.rows.reduce((sum, item) => sum + item.amountMinor, 0), 100_001);
  // Invalid input is rejected, never mis-allocated.
  assert.equal(previewSplitPartnerMinor(-1, previewFundingPartnerBreakdown(partnerOnly)).reconciled, false);
  assert.equal(previewSplitPartnerMinor(100, [{ partnerId: "partner-gamma", bps: 0 }]).reconciled, false);
});

/* ————————————————————— effective resolver precedence ————————————————————— */

test("FUNDING effective: override > campaign default > legacy; unsettled plans fail closed", () => {
  const legacy = { platformBps: 7_000, sellerBps: 3_000, partnerBps: 0 };
  const legacyOnly = previewEffectiveFunding({ benefitId: "b1" }, platformContext, legacy);
  assert.equal(legacyOnly.source, "legacy");
  assert.deepEqual(legacyOnly.split, legacy);

  const defaultPlan = previewNewFundingPlanV2("platform", platformContext);
  const fromDefault = previewEffectiveFunding({ fundingPlanV2: defaultPlan, benefitId: "b1" }, platformContext, legacy);
  assert.equal(fromDefault.source, "campaign-default");
  assert.deepEqual(fromDefault.split, { platformBps: 10_000, sellerBps: 0, partnerBps: 0 });

  const override = plan("shared", [row(1, "platform", "platform", 2_500), row(2, "seller", "seller-1", 7_500)]);
  const fromOverride = previewEffectiveFunding({ fundingPlanV2: defaultPlan, benefitFundingV2: { b1: override }, benefitId: "b1" }, platformContext, legacy);
  assert.equal(fromOverride.source, "benefit-override");
  assert.deepEqual(fromOverride.split, { platformBps: 2_500, sellerBps: 7_500, partnerBps: 0 });
  // A different benefit still inherits the campaign default.
  const sibling = previewEffectiveFunding({ fundingPlanV2: defaultPlan, benefitFundingV2: { b1: override }, benefitId: "b2" }, platformContext, legacy);
  assert.equal(sibling.source, "campaign-default");

  // A present-but-unsettled plan is not resolved to legacy and never defaults to platform.
  const broken = plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 3_000)]);
  const unsettled = previewEffectiveFunding({ fundingPlanV2: broken, benefitId: "b1" }, platformContext, legacy);
  assert.equal(unsettled.ok, false);
  assert.equal(unsettled.split, null);
  assert.ok(unsettled.issues.some((issue) => issue.code === "funding-total"));

  const brokenOverride = previewEffectiveFunding({ fundingPlanV2: defaultPlan, benefitFundingV2: { b1: broken }, benefitId: "b1" }, platformContext, legacy);
  assert.equal(brokenOverride.ok, false);
  assert.equal(brokenOverride.source, "benefit-override");
});

test("FUNDING effective: reward resolution is fail-closed and tier components inherit the split", () => {
  const legacyReward = linePct("b1", 1000);
  const untouched = previewRewardWithEffectiveFunding(legacyReward, {}, platformContext);
  assert.equal(untouched.effective.source, "legacy");
  assert.deepEqual(untouched.reward.funding, legacyReward.funding);

  const broken = plan("shared", [row(1, "platform", "platform", 5_000), row(2, "seller", "seller-1", 5_000.5)]);
  const closed = previewRewardWithEffectiveFunding(legacyReward, { fundingPlanV2: broken }, platformContext);
  assert.equal(closed.effective.ok, false);
  // The fail-closed split is explicitly zero and is itself invalid, so evaluation returns invalid-funding.
  assert.deepEqual(closed.reward.funding, { platformBps: 0, sellerBps: 0, partnerBps: 0 });

  const sharedDefault = plan("shared", [row(1, "platform", "platform", 3_000), row(2, "seller", "seller-1", 7_000)]);
  const tiered: PreviewReward = {
    id: "tier-1", kind: "quantity-tier", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, mode: "all-units", target: { kind: "all" }, repeatEvery: null, repeatCap: null,
    tiers: [
      { ...previewNewTierRow("tier-1-t1", 3, null), maxQuantity: 6, benefits: [
        { kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null },
        { kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null, funding: { platformBps: 10_000, sellerBps: 0, partnerBps: 0 } },
      ] },
    ],
  };
  const resolved = previewRewardWithEffectiveFunding(tiered, { fundingPlanV2: sharedDefault }, platformContext);
  assert.equal(resolved.reward.kind, "quantity-tier");
  const tiers = (resolved.reward as Extract<PreviewReward, { kind: "quantity-tier" }>).tiers;
  assert.deepEqual(tiers[0]!.benefits?.[0]?.funding, { platformBps: 3_000, sellerBps: 7_000, partnerBps: 0 });
  // Explicit component funding is never overwritten by the inherited split.
  assert.deepEqual(tiers[0]!.benefits?.[1]?.funding, { platformBps: 10_000, sellerBps: 0, partnerBps: 0 });
});

/* ————————————————————— seller attribution ————————————————————— */

test("FUNDING attribution: seller money splits per line to the actual selling party and reconciles", () => {
  const lines = [{ lineId: "l1", amountMinor: 30_000 }, { lineId: "l2", amountMinor: 90_000 }];
  const sellers: Record<string, string> = { l1: "seller-a", l2: "seller-b" };
  const attributed = previewAttributeSellerMinor(lines, (lineId) => sellers[lineId] ?? null, 120_000);
  assert.equal(attributed.reconciled, true);
  assert.deepEqual(attributed.bySeller, { "seller-a": 30_000, "seller-b": 90_000 });
  // Seller A is never charged for seller B's line, and the sum matches exactly.
  assert.equal(attributed.lines.reduce((sum, item) => sum + item.amountMinor, 0), 120_000);
  // Unknown seller identity for a line means that line cannot be attributed.
  const unknown = previewAttributeSellerMinor(lines, (lineId) => (lineId === "l1" ? "seller-a" : null), 120_000);
  assert.equal(unknown.reconciled, false);
  assert.deepEqual(Object.keys(unknown.bySeller), ["seller-a"]);
  // One minor unit over three equal lines stays exactly 1 and is deterministic.
  const thirds = previewAttributeSellerMinor([{ lineId: "a", amountMinor: 1 }, { lineId: "b", amountMinor: 1 }, { lineId: "c", amountMinor: 1 }], (id) => `s-${id}`, 1);
  assert.equal(thirds.lines.reduce((sum, item) => sum + item.amountMinor, 0), 1);
  assert.deepEqual(thirds.lines.map((item) => item.lineId), ["a"]);
  assert.equal(previewAttributeSellerMinor(lines, (id) => sellers[id]!, 0).reconciled, true);
});

/* ————————————————————— gift valuation authority ————————————————————— */

test("FUNDING gifts: marketplace authority only with a positive share, otherwise supplier, unknown fails closed", () => {
  const design: PreviewRewardDesign = {
    giftValuationVersion: 2,
    giftValuations: [{ key: "offer:o1", amountMinor: 40_000, currency: "IRR" }],
  };
  const rows = [
    { key: "offer:o1", title: "Offer 1", supplierId: "seller-1", supplierName: "Seller 1", quantity: 1 },
    { key: "offer:o2", title: "Offer 2", supplierId: "seller-2", supplierName: "Seller 2", quantity: 2 },
  ];
  const marketplace = previewGiftValuationRows(rows, { platformBps: 4_000, sellerBps: 6_000, partnerBps: 0 }, design, { marketplaceEditable: true, currency: "IRR" });
  assert.deepEqual(marketplace.map((item) => [item.authority, item.status, item.amountMinor, item.editable]), [
    ["marketplace", "valued", 40_000, true],
    ["marketplace", "missing", null, true],
  ]);
  assert.equal(previewGiftRowsBlocking(marketplace), true);

  // Zero platform share: authority belongs to the supplier; marketplace values are never editable.
  const supplier = previewGiftValuationRows(rows, { platformBps: 0, sellerBps: 10_000, partnerBps: 0 }, design, { marketplaceEditable: true, currency: "IRR" });
  assert.deepEqual(supplier.map((item) => [item.authority, item.status, item.editable]), [
    ["supplier", "valued", false],
    ["supplier", "pending-supplier", false],
  ]);
  // A pending supplier valuation blocks activation.
  assert.equal(previewGiftRowsBlocking(supplier), true);

  // Unknown supplier with no marketplace share cannot be resolved to anyone.
  const unknown = previewGiftValuationRows([{ key: "offer:o3", title: "Offer 3", supplierId: null, quantity: 1 }], { platformBps: 0, sellerBps: 10_000, partnerBps: 0 }, design, { marketplaceEditable: true, currency: "IRR" });
  assert.equal(unknown[0]!.authority, "ambiguous");
  assert.equal(unknown[0]!.status, "ambiguous");
  assert.equal(previewGiftRowsBlocking(unknown), true);

  // A marketplace share without a resolved currency can never be valued.
  const noCurrency = previewGiftValuationRows(rows, { platformBps: 5_000, sellerBps: 5_000, partnerBps: 0 }, design, { marketplaceEditable: true, currency: null });
  assert.equal(noCurrency[0]!.status, "invalid");
  assert.equal(noCurrency[0]!.editable, false);

  // Per-gift versioned values are read only from v2; a scalar legacy value is never treated as per-gift.
  assert.equal(previewGiftValueOf(design, "offer:o1"), 40_000);
  assert.equal(previewGiftValueOf({ giftValuationMinor: 500_000 }, "offer:o1"), null);
  assert.equal(previewGiftValueOf(undefined, "offer:o1"), null);
});

test("FUNDING legacy bridge: a v1 plan mode is displayed but never auto-converted", () => {
  assert.equal(previewLegacyPlanMode({ mode: "partner" }, "platform"), "partner");
  assert.equal(previewLegacyPlanMode(undefined, "platform"), "platform");
  assert.equal(previewLegacyPlanMode(null, "shared"), "shared");
});

/* ————————————————————— simulation integration and after-cap split ————————————————————— */

test("FUNDING simulation: invalid funding blocks the benefit instead of paying from platform", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 100_000, "seller-1")]);
  const reward = linePct("b1", 1000);
  const broken = plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 3_000)]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { fundingPlanV2: broken })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  assert.equal(result.order.lineDiscountMinor, 0);
  assert.equal(result.order.payableMinor, 100_000);
  // A present-but-unsettled plan is a hard campaign block, never a silent platform payment.
  assert.ok(result.rejected.some((item) => item.reason === "conflict-fail-closed" && item.detail === "campaign:funding-total"));
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING simulation: settled per-benefit override drives funding after caps and floors", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 200_000, "seller-1")]);
  // 10% of 200,000 = 20,000, capped to 12,000; split 25/75 after the cap, not before.
  const reward = linePct("b1", 1000, { capMinor: 12_000 } as Partial<PreviewReward>);
  const shared = plan("shared", [row(1, "platform", "platform", 2_500), row(2, "seller", "seller-1", 7_500)]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { benefitFundingV2: { b1: shared } })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.ok(fired);
  assert.equal(fired?.benefitMinor, 12_000);
  assert.deepEqual(fired?.funding, { platformMinor: 3_000, sellerMinor: 9_000, partnerMinor: 0 });
  assert.deepEqual(fired?.sellerAttribution, [{ lineId: "l1", sellerId: "seller-1", amountMinor: 9_000 }]);
  assert.equal(fired?.sellerFundingReconciled, true);
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING simulation: three distinct partners split the aggregate partner amount exactly", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 1_000_001, "seller-1")]);
  // 30% platform +20% selling seller +20% A +15% B +15% C on an odd total that forces rounding.
  const reward: PreviewReward = {
    id: "b1", kind: "cart-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 100_001, minSubtotalMinor: null,
  };
  const shared = plan("shared", [
    row(1, "platform", "platform", 3_000), row(2, "seller", "seller-1", 2_000),
    row(3, "partner", "partner-gamma", 2_000), row(4, "partner", "partner-delta", 1_500), row(5, "partner", "partner-epsilon", 1_500),
  ]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { benefitFundingV2: { b1: shared } })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.ok(fired);
  assert.equal(fired?.benefitMinor, 100_001);
  // Aggregate three-way: 30% / 20% / 50% of 100,001 → largest remainder.
  assert.equal((fired?.funding.platformMinor ?? 0) + (fired?.funding.sellerMinor ?? 0) + (fired?.funding.partnerMinor ?? 0), 100_001);
  // Per-partner amounts must sum exactly to the aggregate partner amount and be named A/B/C.
  const partnerRows = fired?.partnerAttribution ?? [];
  assert.deepEqual(partnerRows.map((item) => item.partnerId).sort(), ["partner-delta", "partner-epsilon", "partner-gamma"]);
  assert.equal(partnerRows.reduce((sum, item) => sum + item.amountMinor, 0), fired?.funding.partnerMinor);
  assert.equal(fired?.partnerFundingReconciled, true);
  // Same share 15/15 → both epsilon and delta get equal BPS; gamma (20%) gets at least as much.
  const byPartner = Object.fromEntries(partnerRows.map((item) => [item.partnerId, item.amountMinor]));
  assert.equal(byPartner["partner-delta"], byPartner["partner-epsilon"]);
  assert.ok(byPartner["partner-gamma"]! >= byPartner["partner-delta"]!);
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING simulation: mixed-seller cart attributes each line to its own selling party", () => {
  const cart = cartOf([
    cartLine("l1", "sample-offer-1001", 30_000, "sample-seller-health"),
    cartLine("l2", "sample-offer-1009", 90_000, "sample-seller-green"),
  ]);
  const reward: PreviewReward = {
    id: "cart-1", kind: "cart-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 40_000, minSubtotalMinor: null,
  };
  const scope = {
    mode: "direct" as const,
    direct: {
      offers: [
        { id: "sample-offer-1001", label: "sample-offer-1001", source: "sample" as const },
        { id: "sample-offer-1009", label: "sample-offer-1009", source: "sample" as const },
      ],
      products: [], variants: [], serverSelection: null,
    },
    dynamic: previewEmptySelectorGroup(),
  };
  const shared = plan("shared", [row(1, "platform", "platform", 2_500), row(2, "seller", "sample-seller-health", 7_500)]);
  const result = previewSimulate({
    campaigns: [platformCampaignWith([{ id: "r1", rewards: [reward], itemScope: scope }], ["sample-seller-health", "sample-seller-green"], { fundingPlanV2: shared })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "cart-1");
  assert.ok(fired);
  assert.equal(fired?.benefitMinor, 40_000);
  // Seller share is 30,000, allocated across the two lines by their own amounts (largest remainder).
  assert.equal((fired?.funding.sellerMinor ?? 0) + (fired?.funding.platformMinor ?? 0), 40_000);
  assert.equal(fired?.funding.platformMinor, 10_000);
  assert.equal(fired?.funding.sellerMinor, 30_000);
  const bySeller = Object.fromEntries((fired?.sellerAttribution ?? []).map((item) => [item.sellerId, item.amountMinor]));
  assert.equal(Object.values(bySeller).reduce((sum, value) => sum + value, 0), fired?.funding.sellerMinor);
  // 30,000 seller money across 10,000/30,000 discounts: 7,500 to health, 22,500 to green.
  assert.deepEqual(bySeller, { "sample-seller-health": 7_500, "sample-seller-green": 22_500 });
  // Each line's seller share never exceeds that line's own allocated discount.
  for (const share of fired?.sellerAttribution ?? []) {
    const allocation = fired?.allocations.find((item) => item.lineId === share.lineId);
    assert.ok(allocation && share.amountMinor <= allocation.amountMinor, `${share.lineId} seller share exceeds its own line discount`);
  }
  assert.equal(fired?.sellerFundingReconciled, true);
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING simulation: legacy campaigns keep their accepted split unchanged", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 100_000, "seller-1")]);
  const legacyFunding = { platformBps: 6_000, sellerBps: 4_000, partnerBps: 0 };
  const reward = linePct("b1", 1000, { funding: legacyFunding } as Partial<PreviewReward>);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }])],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.equal(fired?.benefitMinor, 10_000);
  assert.deepEqual(fired?.funding, { platformMinor: 6_000, sellerMinor: 4_000, partnerMinor: 0 });
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING simulation: a tiered benefit with an override funds every tier share from the split", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 200_000, "seller-1", 3)]);
  const tiers: PreviewTierRow[] = [
    { ...previewNewTierRow("t1", 3, null), maxQuantity: 6, benefits: [{ kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null }] },
  ];
  const reward: PreviewReward = {
    id: "q-tier", kind: "quantity-tier", mode: "all-units", tiers, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    target: { kind: "all" }, repeatEvery: null, repeatCap: null,
  };
  const shared = plan("shared", [row(1, "platform", "platform", 5_000), row(2, "seller", "seller-1", 5_000)]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { fundingPlanV2: shared })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "q-tier");
  assert.ok(fired);
  assert.equal(fired!.benefitMinor, 30_000);
  assert.deepEqual(fired?.funding, { platformMinor: 15_000, sellerMinor: 15_000, partnerMinor: 0 });
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING material terms: v2 funding and overrides invalidate prior acceptance", () => {
  const base = campaignWith([{ id: "r1", rewards: [linePct("b1", 1000)], itemScope: allScope() }]);
  const platformPlan = plan("platform", [row(1, "platform", "platform", 10_000, "100")]);
  const sharedPlan = plan("shared", [row(1, "platform", "platform", 6_000, "60"), row(2, "seller", "seller-1", 4_000, "40")]);
  const empty = previewMaterialTermsFingerprint(base);
  const withDefault = previewMaterialTermsFingerprint({ ...base, fundingPlanV2: platformPlan });
  assert.notEqual(withDefault, empty);
  const withShared = previewMaterialTermsFingerprint({ ...base, fundingPlanV2: sharedPlan });
  assert.notEqual(withShared, withDefault);
  const withOverride = previewMaterialTermsFingerprint({ ...base, fundingPlanV2: sharedPlan, benefitFundingV2: { b1: platformPlan } });
  assert.notEqual(withOverride, withShared);
  // Deterministic: same material input yields the same fingerprint.
  assert.equal(previewMaterialTermsFingerprint({ ...base, fundingPlanV2: sharedPlan }), withShared);
});

test("FUNDING split: one minor across three shares lands exactly once with a stable tie-break", () => {
  const threeWay = { platformBps: 3_333, sellerBps: 3_333, partnerBps: 3_334 };
  const first = previewSplitFunding(1, threeWay);
  assert.equal(first.platformMinor + first.sellerMinor + first.partnerMinor, 1);
  assert.deepEqual(first, { platformMinor: 0, sellerMinor: 0, partnerMinor: 1 });
  // Repeated runs never move the single minor (allocation is deterministic, never random).
  assert.deepEqual(previewSplitFunding(1, threeWay), first);
  // Equal shares tie-break by declaration order, so the same share always receives the minor.
  const equal = { platformBps: 5_000, sellerBps: 5_000, partnerBps: 0 };
  assert.deepEqual(previewSplitFunding(1, equal), { platformMinor: 1, sellerMinor: 0, partnerMinor: 0 });
  assert.equal(previewSplitFunding(0, threeWay).platformMinor + previewSplitFunding(0, threeWay).sellerMinor + previewSplitFunding(0, threeWay).partnerMinor, 0);
});

test("FUNDING prune: deleted or remapped benefits never leave orphan v2 overrides", () => {
  const sharedPlan = plan("shared", [row(1, "platform", "platform", 6_000), row(2, "seller", "seller-1", 4_000)]);
  const overrides = { b1: sharedPlan, b2: sharedPlan };
  assert.deepEqual(Object.keys(previewPruneFundingV2(overrides, ["b1", "b2"]) ?? {}), ["b1", "b2"]);
  assert.deepEqual(Object.keys(previewPruneFundingV2(overrides, ["b1"]) ?? {}), ["b1"]);
  assert.equal(previewPruneFundingV2(overrides, []), undefined);
  assert.deepEqual(Object.keys(previewPruneFundingV2(overrides, ["new-b1", "new-b2"], { b1: "new-b1", b2: "new-b2" }) ?? {}), ["new-b1", "new-b2"]);
  assert.equal(previewPruneFundingV2(undefined, ["b1"]), undefined);
});



/* ————————————————————— R4 actual simulated money per named partner ————————————————————— */

test("FUNDING R4: 1,000,000 IRR splits into exact per-party simulated money", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 1_000_000, "seller-1")]);
  const reward = linePct("b1", 10_000);
  const shared = plan("shared", [
    row(1, "platform", "platform", 3_000), row(2, "seller", "seller-1", 2_000),
    row(3, "partner", "partner-gamma", 2_000), row(4, "partner", "partner-delta", 1_500), row(5, "partner", "partner-epsilon", 1_500),
  ]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { benefitFundingV2: { b1: shared } })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.ok(fired);
  const byParty = previewFiredFundingByParty(fired!);
  assert.equal(byParty.benefitMinor, 1_000_000);
  assert.equal(byParty.platformMinor, 300_000);
  assert.equal(byParty.sellerMinor, 200_000);
  assert.equal(byParty.partnerMinor, 500_000);
  const byPartner = Object.fromEntries(byParty.partners.map((item) => [item.partnerId, item.amountMinor]));
  assert.deepEqual(byPartner, { "partner-gamma": 200_000, "partner-delta": 150_000, "partner-epsilon": 150_000 });
  assert.equal(byParty.partners.reduce((sum, item) => sum + item.amountMinor, 0), 500_000);
  assert.equal(byParty.reconciled, true);
  // Aggregate reconciles to the same exact numbers and to the fired benefit.
  const aggregate = previewSimulatedFundingByParty(result);
  assert.equal(aggregate.platformMinor + aggregate.sellerMinor + aggregate.partnerMinor, 1_000_000);
  assert.equal(aggregate.partnerMinor, 500_000);
  assert.equal(aggregate.reconciled, true);
  assert.ok(previewSimulationIsConsistent(result));
});

test("FUNDING R4: odd total keeps per-partner reconciliation exact at the minor unit", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 1_000_001, "seller-1")]);
  const reward = linePct("b1", 10_000);
  const shared = plan("shared", [
    row(1, "platform", "platform", 3_000), row(2, "seller", "seller-1", 2_000),
    row(3, "partner", "partner-gamma", 2_000), row(4, "partner", "partner-delta", 1_500), row(5, "partner", "partner-epsilon", 1_500),
  ]);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }], { benefitFundingV2: { b1: shared } })],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.ok(fired);
  const byParty = previewFiredFundingByParty(fired!);
  assert.equal(byParty.platformMinor + byParty.sellerMinor + byParty.partnerMinor, 1_000_001);
  assert.equal(byParty.partners.reduce((sum, item) => sum + item.amountMinor, 0), byParty.partnerMinor);
  assert.equal(byParty.reconciled, true);
});

test("FUNDING R4: a partner-free reward reports zero partner money, never a fabricated row", () => {
  const cart = cartOf([cartLine("l1", "offer-1", 200_000, "seller-1")]);
  const reward = linePct("b1", 1_000);
  const result = previewSimulate({
    campaigns: [campaignWith([{ id: "r1", rewards: [reward], itemScope: allScope() }])],
    cart, couponCode: null, edition: "marketplace-platform",
  });
  const fired = result.fired.find((item) => item.rewardId === "b1");
  assert.ok(fired);
  const byParty = previewFiredFundingByParty(fired!);
  assert.equal(byParty.partnerMinor, 0);
  assert.deepEqual(byParty.partners, []);
  assert.equal(byParty.reconciled, true);
});
