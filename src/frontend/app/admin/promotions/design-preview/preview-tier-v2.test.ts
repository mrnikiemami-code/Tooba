import assert from "node:assert/strict";
import test from "node:test";
import {
  PREVIEW_TIER_V2_VERSION,
  previewEvaluateTierV2,
  previewNewTierV2,
  previewParseTierQuantityInput,
  previewRepairTierToV2,
  previewTierIsV2,
  previewTierLegacyUnsupported,
  previewTierQuantitySupport,
  previewTierQuantityToScaled,
  previewTierV2Issues,
  previewTierV2Overlaps,
} from "./preview-tier-v2.ts";
import { GIFT_OFFER_CONTRACT, createGiftOfferSelectionAdapter, previewGiftOfferContractAvailable } from "./preview-gift-offer-adapter.ts";
import type { PreviewCampaign, PreviewConditionNode } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { PREVIEW_FULL_PLATFORM_FUNDING } from "./preview-model-rewards.ts";
import { previewEmptySelectorGroup, type PreviewItemScope } from "./preview-model-item-scope.ts";
import { previewTemplateSeed, previewCart } from "./preview-fixtures.ts";
import { previewNewGroup } from "./preview-model-conditions.ts";
import type { PreviewCartFixture, PreviewCartLine } from "./preview-model-cart.ts";
import { previewSimulate } from "./preview-model-simulation.ts";
import { previewBenefitBlockingIssues, previewNewBenefitDraft } from "./preview-model-benefits-v2.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import { previewMaterialTermsFingerprint } from "./preview-model-participation.ts";

function trueCondition(id: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [{ kind: "predicate", id: `p-${id}`, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null } }]);
}
function scopedCampaign(reward: PreviewReward): PreviewCampaign {
  const base = previewTemplateSeed("P01", "tier-v2-test")!;
  const condition = trueCondition("r1");
  const scope: PreviewItemScope = { mode: "direct", direct: { offers: [{ id: "paid", label: "Paid item", source: "reference" }], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
  return {
    ...base, status: "active", stacking: "stackable", currencyCode: "IRR", validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: null, scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: [{ id: "r1", name: "r1", condition, rewards: [reward], itemScope: scope }],
    activeRuleId: "r1", condition, rewards: [reward],
  };
}
const line = (offerId: string, quantity: number, price = 100_000, seller = "seller-a"): PreviewCartLine => ({
  id: "line-" + offerId + "-" + quantity + "-" + price, offerId, variantId: "variant-" + offerId, categoryId: "cat-general", brandId: "brand-general",
  sellerPartyId: seller, unitPriceMinor: price, quantity, titles: { "lang-en": offerId },
});
const cartOf = (lines: PreviewCartLine[]): PreviewCartFixture => ({ ...previewCart("cart-single"), lines, shippingCostMinor: 0 });

const gift = (offerId: string, qty: number, productTitle: string, authorization: "authorized" | "pending" = "authorized", variantLabel = "Default", sellerName = "Supplier A") => ({
  kind: "gift-pack" as const, percentageBps: null, amountMinor: null, giftOfferId: offerId, giftQty: qty,
  giftMeta: { productTitle, variantLabel, sellerName, capability: "gift-only", authorization },
});
const tier = (id: string, from: number | null, to: number | null, percentageBps: number | null, fixed: number | null, gifts: ReturnType<typeof gift>[] = []): PreviewTierRow => ({
  id,
  minQuantity: from, maxQuantity: to, minSubtotalMinor: null, maxSubtotalMinor: null,
  includeMax: true, includeMin: true, repeatEvery: null, repeatCap: null,
  benefits: [
    ...(percentageBps === null ? [] : [{ kind: "percentage" as const, percentageBps, amountMinor: null, giftOfferId: null, giftQty: null }]),
    ...(fixed === null ? [] : [{ kind: "fixed" as const, percentageBps: null, amountMinor: fixed, giftOfferId: null, giftQty: null }]),
    ...gifts,
  ],
  percentageBps: null, fixedAmountMinor: null,
});
function tierReward(tiers: PreviewTierRow[], mode: "all-units" | "marginal" = "all-units", kind: "quantity-tier" | "spend-tier" = "quantity-tier"): PreviewReward {
  return {
    id: "tier-reward", kind, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, target: { kind: "all" }, tiers, mode, repeatEvery: null, repeatCap: null,
    design: { tierVersion: PREVIEW_TIER_V2_VERSION },
  } as PreviewReward;
}
const run = (reward: PreviewReward, lines: PreviewCartLine[]) => previewSimulate({ campaigns: [scopedCampaign(reward)], cart: cartOf(lines), couponCode: null, edition: "single-store" });

const mandatoryTiers = (): PreviewTierRow[] => [
  tier("t1", 1, 10, 500, 100_000, [gift("gift-shampoo", 1, "Shampoo")]),
  tier("t2", 11, 20, 1000, 200_000, [gift("gift-soap", 2, "Soap")]),
  tier("t3", 21, 30, 2000, 300_000, [gift("gift-toothbrush", 1, "Toothbrush")]),
];

test("TIER-V2 mandatory example: final and cumulative money and gifts", () => {
  const lines = [line("paid", 25, 100_000)];
  const final = run(tierReward(mandatoryTiers(), "all-units"), lines);
  assert.equal(final.order.lineDiscountMinor, 800_000);
  const finalGifts = final.fired.find((row) => row.rewardId === "tier-reward")!.gifts!;
  assert.deepEqual(finalGifts.map((row) => [row.productTitle, row.qty]), [["Toothbrush", 1]]);
  assert.equal(finalGifts[0]!.authorization, "pending", "no authoritative gift contract exists yet; awards stay pending");

  const cumulative = run(tierReward(mandatoryTiers(), "marginal"), lines);
  assert.equal(cumulative.order.lineDiscountMinor, 850_000);
  const cumulativeGifts = cumulative.fired.find((row) => row.rewardId === "tier-reward")!.gifts!;
  assert.deepEqual(cumulativeGifts.map((row) => [row.productTitle, row.qty, row.tierId]), [["Shampoo", 1, "t1"], ["Soap", 2, "t2"], ["Toothbrush", 1, "t3"]]);
  // Exact funding reconciliation for capped cash (platform 100%, no gift valuation mixed into cash).
  assert.equal(cumulative.funding.benefitMinor, 850_000);
  assert.equal(cumulative.funding.platformMinor, 850_000);
  assert.equal(cumulative.funding.sellerMinor, 0);
});

test("TIER-V2 inclusive transitions, singleton, gap, above last and zero", () => {
  const tiers = mandatoryTiers();
  const finalAt = (qty: number) => run(tierReward(tiers, "all-units"), [line("paid", qty, 100_000)]).order.lineDiscountMinor;
  assert.equal(finalAt(10), 150_000, "10 belongs to 1..10 inclusive: 5% of 1,000,000 + 100,000");
  assert.equal(finalAt(11), 310_000, "11 belongs to 11..20: 10% of 1,100,000 + 200,000");
  assert.equal(finalAt(20), 400_000);
  assert.equal(finalAt(21), 720_000, "21 belongs to 21..30: 20% of 2,100,000 + 300,000");
  assert.equal(finalAt(30), 900_000);
  assert.equal(finalAt(31), 0, "above the final bound matches no final tier");
  assert.equal(finalAt(0), 0);
  const cumulativeAt = (qty: number) => run(tierReward(tiers, "marginal"), [line("paid", qty, 100_000)]);
  const c11 = cumulativeAt(11);
  assert.equal(c11.order.lineDiscountMinor, 360_000, "10 units tier1 (50k+100k) + 1 unit tier2 (10k+200k)");
  assert.equal(c11.fired.find((row) => row.rewardId === "tier-reward")!.gifts!.length, 2);
  const c31 = cumulativeAt(31);
  assert.equal(c31.order.lineDiscountMinor, 950_000, "tier3 covers only 21..30: percentage 350,000 + fixed 600,000");
  assert.equal(c31.fired.find((row) => row.rewardId === "tier-reward")!.gifts!.length, 3);
  assert.equal(cumulativeAt(0).order.lineDiscountMinor, 0);
  // Gap: 1..5 and 8..10; final 6/7 none, cumulative 7 keeps tier 1 only.
  const gapTiers = [tier("g1", 1, 5, 1000, 1_000), tier("g2", 8, 10, 2000, 2_000)];
  assert.equal(run(tierReward(gapTiers, "all-units"), [line("paid", 6, 100_000)]).order.lineDiscountMinor, 0);
  const gapCum = run(tierReward(gapTiers, "marginal"), [line("paid", 7, 100_000)]);
  assert.equal(gapCum.order.lineDiscountMinor, 51_000, "tier1 covered 5 units at 10% = 50,000 + fixed 1,000");
  // Singleton [2,2].
  const singleton = [tier("s", 2, 2, 5000, 100)];
  assert.equal(run(tierReward(singleton), [line("paid", 2, 100_000)]).order.lineDiscountMinor, 100_000 + 100);
  assert.equal(run(tierReward(singleton), [line("paid", 3, 100_000)]).order.lineDiscountMinor, 0);
});

test("TIER-V2 eligible-only basis, amount basis and cap", () => {
  const lines = [line("paid", 25, 100_000), line("other", 100, 100_000)];
  const final = run(tierReward(mandatoryTiers(), "all-units"), lines);
  assert.equal(final.order.lineDiscountMinor, 800_000, "unrelated 100 units never affect tier or subtotal");
  const amountTiers: PreviewTierRow[] = [
    { ...tier("a1", null, null, 500, 10_000), minSubtotalMinor: 100_000, maxSubtotalMinor: 1_000_000 },
    { ...tier("a2", null, null, 1000, 20_000), minSubtotalMinor: 1_000_001, maxSubtotalMinor: 5_000_000 },
  ];
  const amountReward = tierReward(amountTiers, "all-units", "spend-tier");
  assert.equal(run(amountReward, [line("paid", 10, 100_000)]).order.lineDiscountMinor, 50_000 + 10_000);
  const amountCum = run(tierReward(amountTiers, "marginal", "spend-tier"), [line("paid", 25, 100_000)]);
  // Tier1 covered spend = 1,000,000 -> 5% = 50,000 + 10,000; tier2 covered spend = 1,500,001 -> 10% = 150,000 + 20,000.
  assert.equal(amountCum.order.lineDiscountMinor, 225_000);
  assert.equal(run(amountReward, [line("other", 10, 100_000)]).order.lineDiscountMinor, 0, "ineligible spend is not a basis");
  // Cap to eligible subtotal: huge fixed vs small subtotal.
  const huge = run(tierReward([tier("h", 1, 5, 10_000, 9_999_999_999)], "all-units"), [line("paid", 2, 100_000), line("other", 2, 100_000)]);
  assert.equal(huge.order.lineDiscountMinor, 200_000, "cash is capped by the eligible subtotal only");
});

test("TIER-V2 validation: bounds, overlaps, benefit completeness and legacy repair", () => {
  assert.deepEqual(previewTierV2Issues(tierReward(mandatoryTiers())) .filter((issue) => issue !== "tier-v2-gift-pending"), []);
  assert.ok(previewTierV2Issues(tierReward(mandatoryTiers())).includes("tier-v2-gift-pending"), "gift contract pending blocks validation");
  // Authorized fixture validation succeeds only when the contract flag is true.
  assert.deepEqual(previewTierV2Issues(tierReward(mandatoryTiers()), true), []);
  assert.ok(previewTierV2Issues(tierReward([tier("x", 10, 20, 1000, 100), tier("y", 20, 30, 1000, 100)])).includes("tier-v2-overlap"));
  assert.equal(previewTierV2Overlaps(tier("a", 1, 10, null, null), tier("b", 11, 20, null, null), "quantity"), false);
  assert.ok(previewTierV2Issues(tierReward([tier("x", null, 10, 1000, null)])).includes("tier-v2-bounds"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 5, 2, 1000, null)])).includes("tier-v2-bounds"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 0, 5, 1000, null)])).includes("tier-v2-bounds"));
  assert.ok(previewTierV2Issues(tierReward([{ ...tier("x", 1, 5, null, null) }])).includes("tier-v2-benefit-empty"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 1, 5, 0, 100)])).includes("tier-v2-benefit-invalid"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 1, 5, null, 0)])).includes("tier-v2-benefit-invalid"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 1, 5, 500, 100, [gift("g", 1, "G"), gift("g", 2, "G")])]), true).includes("tier-v2-gift-invalid"));
  assert.ok(previewTierV2Issues(tierReward([tier("x", 1, 5, 500, 100, [gift("g", 1, "G", "pending")])]), true).includes("tier-v2-gift-pending"));
  assert.ok(previewTierV2Issues(tierReward([{ ...tier("x", 1, 5, 500, null), repeatEvery: 2 }])).includes("tier-v2-repeat-unsupported"));
  // New draft starts as v2 with empty components (no fabricated rate).
  const draft = previewNewBenefitDraft("tiered", "new", false) as Extract<PreviewReward, { kind: "quantity-tier" }>;
  assert.equal(previewTierIsV2(draft), true);
  assert.deepEqual(previewTierV2Issues(draft), ["tier-v2-bounds", "tier-v2-benefit-empty"]);
  // Legacy shape keeps the historical evaluator and exposes explicit repair.
  const legacy = {
    id: "legacy-tier", kind: "quantity-tier", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, target: { kind: "all" },
    tiers: [
      { id: "l1", minQuantity: 30, maxQuantity: 40, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: false, includeMin: true, percentageBps: 2000, fixedAmountMinor: null },
      { id: "l2", minQuantity: 40, maxQuantity: null, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: false, includeMin: true, percentageBps: null, fixedAmountMinor: 5000 },
    ],
  } as Extract<PreviewReward, { kind: "quantity-tier" }>;
  assert.equal(previewTierIsV2(legacy), false);
  assert.equal(previewTierLegacyUnsupported(legacy), true, "open upper bound cannot be converted without disclosing semantics");
  const legacyFinite = { ...legacy, tiers: [{ ...legacy.tiers[0]! }, { ...legacy.tiers[1]!, maxQuantity: 50 }] };
  const repaired = previewRepairTierToV2(legacyFinite);
  assert.equal(repaired.ok, true);
  assert.equal(previewTierIsV2(repaired.reward), true);
  assert.equal(repaired.reward.tiers[0]!.maxQuantity, 39, "legacy [30,40) converts explicitly to inclusive 30..39");
  assert.equal(repaired.reward.tiers[1]!.maxQuantity, 49);
  assert.equal(previewTierLegacyUnsupported({ ...legacy, tiers: [{ ...legacy.tiers[0]!, repeatEvery: 10 }] }), true);
  // Legacy previewNewTierBenefitRow itself stays legacy (no tierVersion).
  assert.equal(previewTierV2Issues(tierReward([previewNewTierV2("x")])).includes("tier-v2-bounds"), true);
});

test("GIFT OFFER contract adapter is explicitly pending/fail-closed; no sale Offer is treated as gift", async () => {
  assert.equal(GIFT_OFFER_CONTRACT.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.equal(previewGiftOfferContractAvailable(), false);
  assert.ok(GIFT_OFFER_CONTRACT.missingGates.some((gate) => /gift capability/i.test(gate)));
  assert.ok(GIFT_OFFER_CONTRACT.existingCallerAudit.some((caller) => caller.startsWith("gift-product")));
  const adapter = createGiftOfferSelectionAdapter();
  const page = await adapter.readPage({ search: "شامپو", page: 1, pageSize: 20 });
  assert.equal(page.status, "pending");
  assert.deepEqual(page.rows, []);
  assert.equal(page.total, 0);
  assert.equal(page.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.deepEqual(await adapter.resolveSelected(["anything"]), { status: "pending", rows: [] });
  assert.equal((await adapter.validateSelection(["anything"])).ok, false);
  // Gift-only tier with a pending fixture is never a valid saved benefit without the contract.
  const pendingReward = tierReward([tier("g", 1, 5, null, null, [gift("gift-x", 1, "Gift X", "pending")])]);
  assert.ok(previewBenefitBlockingIssues(pendingReward, { scopeManaged: true }).includes("tier-benefit-invalid"));
  assert.equal(previewTierV2Issues(pendingReward).includes("tier-v2-gift-pending"), true);
});

test("TIER-V2 tier gifts/quantities and mode participate in the material participation fingerprint", () => {
  const campaign = scopedCampaign(tierReward(mandatoryTiers(), "all-units"));
  const baseFingerprint = previewMaterialTermsFingerprint(campaign, { r1: "scope-fp" });
  const changedQty = scopedCampaign({ ...tierReward(mandatoryTiers(), "all-units"), tiers: mandatoryTiers().map((row, index) => index === 1 ? { ...row, benefits: (row.benefits ?? []).map((benefit) => benefit.kind === "gift-pack" ? { ...benefit, giftQty: 5 } : benefit) } : row) } as PreviewReward);
  const changedMode = scopedCampaign(tierReward(mandatoryTiers(), "marginal"));
  const changedScope = previewMaterialTermsFingerprint(campaign, { r1: "scope-fp-2" });
  assert.notEqual(previewMaterialTermsFingerprint(changedQty, { r1: "scope-fp" }), baseFingerprint, "gift quantity change invalidates consent");
  assert.notEqual(previewMaterialTermsFingerprint(changedMode, { r1: "scope-fp" }), baseFingerprint, "mode change invalidates consent");
  assert.notEqual(changedScope, baseFingerprint, "scope fingerprint change invalidates consent");
});

const support = (precision: number) => ({ status: "authoritative" as const, precision });
const fractionalReward = (tiers: PreviewTierRow[], precision: number | undefined, mode: "all-units" | "marginal" = "all-units"): PreviewReward => ({
  ...tierReward(tiers, mode),
  design: { tierVersion: PREVIEW_TIER_V2_VERSION, ...(precision === undefined ? {} : { quantityPrecision: precision }) },
} as PreviewReward);

test("TIER-V2 quantity precision: whole-only rejects decimals, authoritative fractional scope enables them", () => {
  // Backward compatibility: existing v2 data without quantityPrecision behaves as whole units.
  const legacyShape = fractionalReward([tier("t1", 1, 5, 1000, null)], undefined);
  assert.deepEqual(previewTierV2Issues(legacyShape), []);
  const fractionalNoPrecision = fractionalReward([tier("t1", 1, 2.5, 1000, null)], undefined);
  assert.ok(previewTierV2Issues(fractionalNoPrecision).includes("tier-v2-bounds"), "2.5 rejected when precision is absent/whole");
  // All-whole authoritative scope rejects 2.5 even if the stored design claims precision.
  const fractional = fractionalReward([tier("t1", 1, 2.5, 1000, null)], 1);
  assert.ok(previewTierV2Issues(fractional, false, support(0)).includes("tier-v2-bounds"));
  // One fractional product in scope resolves precision 1/2/3 from server (authoritative max over full scope).
  assert.deepEqual(previewTierV2Issues(fractional, false, support(1)), []);
  assert.deepEqual(previewTierV2Issues(fractional, false, support(3)), []);
  // Scope change to whole-only blocks the prior decimal tier without rounding/dropping stored values.
  const blocked = previewTierV2Issues(fractional, false, support(0));
  assert.ok(blocked.includes("tier-v2-bounds"));
  assert.equal(fractional.kind === "quantity-tier" ? fractional.tiers[0]!.maxQuantity : null, 2.5);
  // Unknown/unavailable precision never degrades to confirmed whole-unit.
  assert.ok(previewTierV2Issues(fractional, false, { status: "pending" }).includes("tier-v2-quantity-pending"));
  assert.ok(previewTierV2Issues(fractional, false, { status: "unavailable" }).includes("tier-v2-quantity-unavailable"));
  // Excess precision rejected.
  const excess = fractionalReward([tier("t1", 1, 2.555, 1000, null)], 3);
  assert.ok(previewTierV2Issues(excess, false, support(2)).includes("tier-v2-bounds"));
  assert.deepEqual(previewTierV2Issues(excess, false, support(3)), []);
  // Support helper mapping.
  assert.deepEqual(previewTierQuantitySupport(undefined, { status: "loading" }), { status: "pending" });
  assert.deepEqual(previewTierQuantitySupport(undefined, { status: "unconfigured" }), { status: "pending" });
  assert.deepEqual(previewTierQuantitySupport(undefined, { status: "unavailable" }), { status: "unavailable" });
  const ready = (quantityDecimalPlaces: number | null) => ({ status: "ready" as const, result: {
    status: "valid", issueCodes: [], fingerprint: "fp", productCount: 2, offerCount: 2, sellerCount: 1, products: [], sellerIds: [],
    eligibleOfferCount: null, ineligibleOfferCount: null, quantityDecimalPlaces,
  } });
  assert.deepEqual(previewTierQuantitySupport(undefined, ready(2)), { status: "authoritative", precision: 2 });
  assert.deepEqual(previewTierQuantitySupport(undefined, ready(0)), { status: "authoritative", precision: 0 });
  assert.deepEqual(previewTierQuantitySupport(undefined, ready(null)), { status: "unavailable" });
});

test("TIER-V2 fractional overlap and inclusive decimal bounds at precision 3", () => {
  const tiers = [tier("a", 1, 2.5, 1000, null), tier("b", 2.501, 5, 1000, null)];
  const reward = fractionalReward(tiers, 3);
  assert.deepEqual(previewTierV2Issues(reward, false, support(3)), []);
  assert.equal(previewTierV2Overlaps(tiers[0]!, tiers[1]!, "quantity", 3), false, "1..2.500 and 2.501..5 do not overlap");
  const touching = [tier("a", 1, 2.5, 1000, null), tier("b", 2.5, 5, 1000, null)];
  assert.equal(previewTierV2Overlaps(touching[0]!, touching[1]!, "quantity", 3), true, "inclusive shared boundary overlaps");
  assert.ok(previewTierV2Issues(fractionalReward(touching, 3), false, support(3)).includes("tier-v2-overlap"));
});

test("TIER-V2 exact fractional boundary and cumulative covered quanta", () => {
  // Precision 3: 1..2.500 covers 1501 quanta (0.001 units each), not 2.5 whole units.
  const exact = fractionalReward([tier("a", 1, 2.5, 1000, null)], 3, "marginal");
  const evalA = previewEvaluateTierV2(exact as Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>, 2.5, 2_500_000, 2.5);
  assert.equal(evalA.benefitMinor, 150_100, "10% of 2,500,000 allocated over 1501/2500 quanta");
  // Precision 2 cumulative: t1 1..2.50 at 10%, t2 2.51..5 at 20% + 5000 fixed.
  const tiers = [tier("t1", 1, 2.5, 1000, null), tier("t2", 2.51, 5, 2000, 5000)];
  const cum = fractionalReward(tiers, 2, "marginal");
  const evalCum = previewEvaluateTierV2(cum as Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>, 3.25, 3_250_000, 3.25);
  assert.equal(evalCum.benefitMinor, 151_000 + 150_000 + 5_000);
  assert.deepEqual(evalCum.matchedTierIds, ["t1", "t2"]);
  // Final boundaries: 2.50 lands in t1, 2.51 lands in t2, 5.01 matches nothing.
  const final = fractionalReward(tiers, 2, "all-units") as Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
  assert.deepEqual(previewEvaluateTierV2(final, 2.5, 1_000_000, 2.5).matchedTierIds, ["t1"]);
  assert.deepEqual(previewEvaluateTierV2(final, 2.51, 1_000_000, 2.51).matchedTierIds, ["t2"]);
  assert.deepEqual(previewEvaluateTierV2(final, 5.01, 1_000_000, 5.01).matchedTierIds, []);
  // Singleton decimal [2.5, 2.5].
  const singleton = fractionalReward([tier("s", 2.5, 2.5, 500, null)], 2, "all-units") as Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
  assert.equal(previewEvaluateTierV2(singleton, 2.5, 100_000, 2.5).benefitMinor, 5_000);
  assert.equal(previewEvaluateTierV2(singleton, 2.49, 100_000, 2.49).benefitMinor, 0);
  assert.equal(previewEvaluateTierV2(singleton, 2.51, 100_000, 2.51).benefitMinor, 0);
  // Amount basis remains unchanged.
  const amount = { ...tierReward([{ ...tier("a1", null, null, 500, 10_000), minSubtotalMinor: 100_000, maxSubtotalMinor: 1_000_000 }], "all-units", "spend-tier") } as Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
  assert.equal(previewEvaluateTierV2(amount, 1_000_000, 1_000_000, 1).benefitMinor, 60_000);
  assert.deepEqual(previewTierV2Issues(amount, true), []);
});

test("TIER-V2 quantity input parsing preserves localized raw editing and rejects excess precision", () => {
  assert.deepEqual(previewParseTierQuantityInput("", 2), { kind: "empty" });
  assert.deepEqual(previewParseTierQuantityInput("۲٫۵", 1), { kind: "valid", value: 2.5, scaled: 25 });
  assert.deepEqual(previewParseTierQuantityInput("2.5", 1), { kind: "valid", value: 2.5, scaled: 25 });
  assert.deepEqual(previewParseTierQuantityInput("2,5", 1), { kind: "valid", value: 2.5, scaled: 25 });
  assert.deepEqual(previewParseTierQuantityInput("۲٫", 1), { kind: "incomplete" });
  assert.deepEqual(previewParseTierQuantityInput("2.50", 2), { kind: "valid", value: 2.5, scaled: 250 });
  assert.deepEqual(previewParseTierQuantityInput("2.5001", 3), { kind: "invalid" });
  assert.deepEqual(previewParseTierQuantityInput("0", 2), { kind: "invalid" });
  assert.deepEqual(previewParseTierQuantityInput("-1", 2), { kind: "invalid" });
  assert.deepEqual(previewParseTierQuantityInput("abc", 2), { kind: "invalid" });
  assert.equal(previewTierQuantityToScaled(2.5, 0), null);
  assert.equal(previewTierQuantityToScaled(2.5, 1), 25);
  assert.equal(previewTierQuantityToScaled(2.5, 3), 2500);
});
