import assert from "node:assert/strict";
import test from "node:test";
import {
  PREVIEW_BENEFIT_CATALOG, previewBenefitBlockingIssues, previewBenefitUiType, previewCloneBenefitsForCampaign,
  previewNewBenefitDraft, previewNewTierBenefitRow, previewRemapBenefitFunding, previewRemoveBenefit,
} from "./preview-model-benefits-v2.ts";
import { previewNewTierRow, previewRepeatMultiplier } from "./preview-model-tiers.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

const plan = { mode: "platform" as const, allocations: [{ id: "a1", partyType: "platform" as const, partyId: "platform", shareBps: 10000, agreement: "not-required" as const }] };

test("BENEFITS-V2 mapping: nine catalog choices map to existing kinds; exactly two gift cards; legacy kinds stay explicit", () => {
  assert.equal(PREVIEW_BENEFIT_CATALOG.length, 9);
  assert.deepEqual(PREVIEW_BENEFIT_CATALOG.map((entry) => entry.type), [
    "percentage", "fixed", "set-price", "tiered", "gift-product", "gift-choice", "shipping", "cashback", "loyalty",
  ]);
  assert.equal(PREVIEW_BENEFIT_CATALOG.filter((entry) => entry.group === "gifts").length, 2);
  assert.deepEqual(PREVIEW_BENEFIT_CATALOG.filter((entry) => entry.group === "gifts").map((entry) => entry.type), ["gift-product", "gift-choice"]);
  // Eight visible cards in default authoring (set-price hidden when scope price is unavailable) with no bundle gift card.
  assert.equal(PREVIEW_BENEFIT_CATALOG.filter((entry) => entry.type !== "set-price").length, 8);
  assert.equal(PREVIEW_BENEFIT_CATALOG.some((entry) => entry.type === "gift-bundle"), false);
  assert.equal(previewBenefitUiType({ kind: "cart-percentage" } as PreviewReward), "percentage");
  assert.equal(previewBenefitUiType({ kind: "bundle-price" } as PreviewReward), "set-price");
  assert.equal(previewBenefitUiType({ kind: "gift-line", giftMode: "pack" } as PreviewReward), "gift-bundle");
  assert.equal(previewBenefitUiType({ kind: "nth-item" } as PreviewReward), "legacy");
  assert.equal(previewBenefitUiType({ kind: "referral" } as PreviewReward), "legacy");
});

test("BENEFITS-V2 drafts are neutral: no fabricated offers, rates, choices or methods", () => {
  const percent = previewNewBenefitDraft("percentage", "b1", true);
  assert.equal(percent.kind, "line-percentage");
  assert.equal((percent as Extract<PreviewReward, { kind: "line-percentage" }>).percentageBps, 0);
  assert.equal((percent as Extract<PreviewReward, { kind: "line-percentage" }>).design?.targetMode, "matched");
  const cartFallback = previewNewBenefitDraft("fixed", "b2", false);
  assert.equal((cartFallback as Extract<PreviewReward, { kind: "line-fixed" }>).design?.targetMode, "cart");
  const price = previewNewBenefitDraft("set-price", "b3", true) as Extract<PreviewReward, { kind: "line-target-price" }>;
  assert.equal(price.design?.offerSelection, null);
  assert.deepEqual(price.target, { kind: "offer", ids: [] });
  const gift = previewNewBenefitDraft("gift-product", "b4", true) as Extract<PreviewReward, { kind: "gift-line" }>;
  assert.equal(gift.giftVariantId, "");
  assert.equal(gift.design?.giftVersion, 2);
  assert.deepEqual(gift.design?.giftItems, []);
  const bundle = previewNewBenefitDraft("gift-bundle", "b5", true) as Extract<PreviewReward, { kind: "gift-line" }>;
  assert.equal(bundle.design?.giftBundleId, "");
  const choice = previewNewBenefitDraft("gift-choice", "b6", true) as Extract<PreviewReward, { kind: "gift-line" }>;
  assert.equal(choice.chooseCount, 1);
  assert.equal(choice.design?.giftVersion, 2);
  assert.deepEqual(choice.design?.giftItems, []);
  const tiered = previewNewBenefitDraft("tiered", "b7", true) as Extract<PreviewReward, { kind: "quantity-tier" }>;
  assert.equal(tiered.tiers.length, 1);
  assert.deepEqual(tiered.tiers[0]!.benefits, []);
  assert.equal(tiered.design?.tierVersion, 2);
  const shipping = previewNewBenefitDraft("shipping", "b8", true) as Extract<PreviewReward, { kind: "shipping" }>;
  assert.deepEqual(shipping.targetMethods, []);
});

test("BENEFITS-V2 validation blocks incomplete creations but accepts complete examples", () => {
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("percentage", "p", true)).includes("rate-zero"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("fixed", "f", true)).includes("amount-zero"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("set-price", "s", true)).includes("price-no-offers"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("gift-product", "g", true)).includes("gift-items-empty"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("gift-bundle", "gb", true)).includes("gift-bundle-missing"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("gift-choice", "gc", true)).includes("gift-items-empty"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("cashback", "c", true)).includes("cashback-zero"));
  assert.ok(previewBenefitBlockingIssues(previewNewBenefitDraft("loyalty", "l", true)).includes("loyalty-zero"));

  const percentage: PreviewReward = { ...previewNewBenefitDraft("percentage", "ok", true), percentageBps: 2000 } as PreviewReward;
  assert.deepEqual(previewBenefitBlockingIssues(percentage), []);
  const giftItem = {
    kind: "offer" as const, key: "offer:gift-offer-1", offerId: "gift-offer-1", productTitle: "Gift", variantLabel: "Default",
    sellerId: "seller-1", sellerName: "Seller", quantity: 2, quantityPrecision: 0, capability: "gift-only" as const, authorization: "authorized" as const,
  };
  const productGift = previewNewBenefitDraft("gift-product", "gift-product-ok", true) as Extract<PreviewReward, { kind: "gift-line" }>;
  assert.deepEqual(previewBenefitBlockingIssues({ ...productGift, design: { ...productGift.design, giftItems: [giftItem] } }), []);
  const choiceGift = previewNewBenefitDraft("gift-choice", "gift-choice-empty", true) as Extract<PreviewReward, { kind: "gift-line" }>;
  assert.ok(previewBenefitBlockingIssues(choiceGift).includes("gift-items-empty"));
  assert.deepEqual(previewBenefitBlockingIssues({ ...choiceGift, design: { ...choiceGift.design, giftItems: [{ ...giftItem, quantity: 1 }] } }), []);
  const unitPrice: PreviewReward = {
    kind: "line-target-price", id: "sp", funding: { platformBps: 10000, sellerBps: 0, partnerBps: 0 }, priceMinor: 1000,
    target: { kind: "offer", ids: ["offer-1"] }, design: { targetMode: "selected", offerPrices: [{ offerId: "offer-1", priceMinor: 1000, currentMinor: 5000 }] },
  };
  assert.deepEqual(previewBenefitBlockingIssues(unitPrice), []);
});

test("BENEFITS-V2 tiers: explicit bounds, overlaps and repeat boundaries", () => {
  const base: PreviewReward = { ...previewNewBenefitDraft("tiered", "t", true), design: undefined } as PreviewReward;
  const tiers = base.kind === "quantity-tier" ? base.tiers : [];
  const valid: PreviewReward = {
    ...(base as Extract<PreviewReward, { kind: "quantity-tier" }>),
    tiers: [
      { ...tiers[0]!, minQuantity: 30, maxQuantity: 40, includeMax: false, benefits: [{ kind: "percentage", percentageBps: 2000, amountMinor: null, giftOfferId: null, giftQty: null }, { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-2", giftQty: 1 }] },
      { ...tiers[0]!, id: "t2", minQuantity: 40, maxQuantity: null, includeMax: false, repeatEvery: 30, repeatCap: null, benefits: [{ kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-2", giftQty: 1 }] },
    ],
  } as PreviewReward;
  assert.deepEqual(previewBenefitBlockingIssues(valid), []);
  assert.equal(previewRepeatMultiplier(30, null, 95), 3);
  const overlap: PreviewReward = { ...(valid as Extract<PreviewReward, { kind: "quantity-tier" }>), tiers: [
    { ...(valid as Extract<PreviewReward, { kind: "quantity-tier" }>).tiers[0]!, minQuantity: 30, maxQuantity: 41 },
    { ...(valid as Extract<PreviewReward, { kind: "quantity-tier" }>).tiers[1]!, minQuantity: 40 },
  ] };
  assert.ok(previewBenefitBlockingIssues(overlap).includes("tier-overlap"));
  const badBounds: PreviewReward = { ...(valid as Extract<PreviewReward, { kind: "quantity-tier" }>), tiers: [previewNewTierRow("bad", 40, null)] };
  assert.ok(previewBenefitBlockingIssues(badBounds).includes("tier-bounds"));
  const emptyTier: PreviewReward = { ...(valid as Extract<PreviewReward, { kind: "quantity-tier" }>), tiers: [previewNewTierBenefitRow("empty", "quantity")] };
  assert.ok(previewBenefitBlockingIssues(emptyTier).includes("tier-benefit-empty"));
});

test("BENEFITS-V2 duplication: independent IDs, funding remap, no shared mutable state", () => {
  const original: PreviewReward = { ...previewNewBenefitDraft("percentage", "benefit-1", true), percentageBps: 1500 } as PreviewReward;
  const { rewards, idMap } = previewCloneBenefitsForCampaign([original], "copy-1");
  assert.equal(rewards[0]!.id, "copy-1-b1");
  assert.equal(idMap["benefit-1"], "copy-1-b1");
  assert.notEqual(rewards[0], original);
  const planA = { ...plan, allocations: [...plan.allocations] };
  const remapped = previewRemapBenefitFunding({ "benefit-1": planA, orphan: planA }, idMap);
  assert.deepEqual(Object.keys(remapped ?? {}), ["copy-1-b1"]);
  const removed = previewRemoveBenefit([original, { ...original, id: "benefit-2" }], { "benefit-1": planA, "benefit-2": planA }, "benefit-1");
  assert.deepEqual(removed.rewards.map((reward) => reward.id), ["benefit-2"]);
  assert.deepEqual(Object.keys(removed.benefitFunding ?? {}), ["benefit-2"]);
});


test("selected benefit must not silently expand to whole cart; preview bulk retains only descriptor", () => {
  const base = previewNewBenefitDraft("percentage", "selected", false) as Extract<PreviewReward,{kind:"line-percentage"}>;
  const selected = {...base, percentageBps:1250, design:{targetMode:"selected" as const}};
  assert.ok(previewBenefitBlockingIssues(selected).includes("target-incomplete"));
  assert.ok(previewBenefitBlockingIssues({...selected,target:{kind:"offer",ids:[]}}).includes("target-incomplete"));
  assert.deepEqual(previewBenefitBlockingIssues({...selected,target:{kind:"offer",ids:["offer-1"]}}),[]);
  const snapshot = {selectionId:"preview-only",selectedCount:500000,filterSnapshot:{filters:{},search:"test"}};
  const bulk = {...selected,target:{kind:"offer" as const,ids:[]},design:{...selected.design,targetSelectionPreview:snapshot}};
  assert.deepEqual(previewBenefitBlockingIssues(bulk),[]);
  assert.equal(bulk.target.ids.length,0);
  assert.equal(bulk.design.targetSelectionPreview.selectedCount,500000);
});


test("fixed amount authoring requires a positive integer amount and an explicit valid repeat quantity", () => {
  const draft = previewNewBenefitDraft("fixed", "fixed-uat", false) as Extract<PreviewReward, {kind:"line-fixed"}>;
  const valid = {...draft, amountMinor: 100000};
  assert.deepEqual(previewBenefitBlockingIssues(valid), []);
  assert.ok(previewBenefitBlockingIssues({...valid, amountMinor: Infinity}).includes("amount-zero"));
  // Legacy aggregate repeat settings (no fixedMode) remain distinguishable and require explicit repair.
  const repeating = {...valid, design:{...valid.design, amountBasis:"total" as const, repeatEnabled:true}};
  assert.ok(previewBenefitBlockingIssues(repeating).includes("repeat-legacy-repair"));
  const legacyConfigured = {...repeating,design:{...repeating.design,repeatStep:30,repeatCap:3}};
  assert.ok(previewBenefitBlockingIssues(legacyConfigured).includes("repeat-legacy-repair"));
  // New complete-combination authoring validates every product row strictly.
  const combo = {...valid, design:{...valid.design, fixedMode:"combination" as const, amountBasis:"total" as const, repeatEnabled:false, repeatStep:null, repeatCap:3, combinationQuantities:[{productId:"p1",productName:"A",quantity:2}]}};
  assert.deepEqual(previewBenefitBlockingIssues(combo),[]);
  assert.ok(previewBenefitBlockingIssues({...combo,design:{...combo.design,combinationQuantities:[{productId:"p1",productName:"A",quantity:null}]}}).includes("repeat-invalid"));
  assert.ok(previewBenefitBlockingIssues({...combo,design:{...combo.design,combinationQuantities:[]}}).includes("repeat-invalid"));
  assert.ok(previewBenefitBlockingIssues({...combo,design:{...combo.design,repeatEnabled:true}}).includes("repeat-invalid"));
  assert.ok(previewBenefitBlockingIssues({...combo,design:{...combo.design,repeatStep:30}}).includes("repeat-invalid"));
  const perUnit = {...valid, design:{...valid.design, fixedMode:"per-unit" as const, amountBasis:"per-unit" as const, repeatEnabled:false, repeatStep:null}};
  assert.deepEqual(previewBenefitBlockingIssues(perUnit),[]);
  assert.ok(previewBenefitBlockingIssues({...perUnit,design:{...perUnit.design,repeatEnabled:true}}).includes("repeat-invalid"));
});


test("special price blocks incomplete rows and above-current prices",()=>{
 const draft=previewNewBenefitDraft("set-price","sp-test",false) as Extract<PreviewReward,{kind:"line-target-price"}>;
 const configured={...draft,target:{kind:"offer" as const,ids:["live-1"]},design:{...draft.design,offerPrices:[{offerId:"live-1",priceMinor:90,currentMinor:100,currency:"IRR"}]}};
 assert.deepEqual(previewBenefitBlockingIssues(configured),[]);
 assert.ok(previewBenefitBlockingIssues({...configured,design:{...configured.design,offerPrices:[{...configured.design.offerPrices[0]!,priceMinor:101}]}}).includes("price-exceeds-current"));
 assert.ok(previewBenefitBlockingIssues({...configured,design:{...configured.design,offerPrices:[{...configured.design.offerPrices[0]!,priceMinor:0}]}}).includes("price-no-offers"));
});

test("canonical SetPrice validation: common price + server selection reference; legacy rows stay supported", () => {
  const draft = previewNewBenefitDraft("set-price", "sp-canonical", false) as Extract<PreviewReward, { kind: "line-target-price" }>;
  assert.ok(previewBenefitBlockingIssues(draft, { currency: "IRR" }).includes("selection-missing"));
  assert.ok(previewBenefitBlockingIssues(draft, { currency: "IRR" }).includes("price-no-offers"));
  const selection = { selectionSetId: "01a274d3-5fd2-7000-85a9-c23b11f3638d", setRevision: 1, memberCount: 1000, currency: "IRR", specialPriceMinor: 999_000 };
  const ready = { ...draft, priceMinor: 999_000, design: { ...draft.design, offerSelection: selection } } as PreviewReward;
  assert.deepEqual(previewBenefitBlockingIssues(ready, { currency: "IRR" }), []);
  assert.ok(previewBenefitBlockingIssues(ready, { currency: "USD" }).includes("price-currency"));
  assert.ok(previewBenefitBlockingIssues(ready, { currency: "" }).includes("price-campaign-currency"));
  assert.ok(previewBenefitBlockingIssues({ ...ready, priceMinor: 0 } as PreviewReward, { currency: "IRR" }).includes("price-no-offers"));
  const zeroMembers = { ...ready, design: { ...ready.design, offerSelection: { ...selection, memberCount: 0 } } } as PreviewReward;
  assert.ok(previewBenefitBlockingIssues(zeroMembers, { currency: "IRR" }).includes("selection-missing"));
  // Mixed legacy rows remain validated by the historical path without migration.
  const legacy: PreviewReward = {
    kind: "line-target-price", id: "sp-legacy", funding: { platformBps: 10000, sellerBps: 0, partnerBps: 0 }, priceMinor: 0,
    target: { kind: "offer", ids: ["offer-1"] }, design: { targetMode: "selected", offerPrices: [{ offerId: "offer-1", priceMinor: 1000, currentMinor: 5000 }] },
  };
  assert.deepEqual(previewBenefitBlockingIssues(legacy), []);
});


test("shipping requires a positive bounded rate or amount and at least one selected method", () => {
  const shipping = previewNewBenefitDraft("shipping", "shipping-owner", true) as Extract<PreviewReward, {kind:"shipping"}>;
  assert.deepEqual(previewBenefitBlockingIssues(shipping), []);
  for (const rate of [0, -100, 10001, Infinity, NaN, 123.45]) {
    assert.ok(previewBenefitBlockingIssues({...shipping, mode:"percentage", percentageBps:rate}).includes("shipping-amount"));
  }
  assert.deepEqual(previewBenefitBlockingIssues({...shipping, mode:"percentage", percentageBps:1250}), []);
  for (const amount of [0, -1, Infinity, NaN]) {
    assert.ok(previewBenefitBlockingIssues({...shipping, mode:"fixed", amountMinor:amount}).includes("shipping-amount"));
  }
  assert.ok(previewBenefitBlockingIssues({...shipping, design:{...shipping.design, methodMode:"selected"},targetMethods:[]}).includes("shipping-methods"));
  assert.deepEqual(previewBenefitBlockingIssues({...shipping, design:{...shipping.design, methodMode:"selected"},targetMethods:["express"]}), []);
});


test("loyalty v2 authoring requires positive whole points and explicit spend increment", () => {
  const reward = previewNewBenefitDraft("loyalty", "loyalty-owner", true) as Extract<PreviewReward, {kind:"loyalty-points"}>;
  assert.equal(reward.design?.loyaltyVersion, 2);
  assert.equal(reward.fixedPoints, 0);
  assert.equal(reward.design?.incrementMinor, 0);
  assert.equal(reward.design?.pointsPerIncrement, 0);
  assert.ok(previewBenefitBlockingIssues(reward).includes("loyalty-zero"));
  for (const value of [0, -1, 1.5, NaN, Infinity, Number.MAX_SAFE_INTEGER + 1]) {
    assert.ok(previewBenefitBlockingIssues({...reward,fixedPoints:value}).includes("loyalty-zero"));
  }
  assert.deepEqual(previewBenefitBlockingIssues({...reward,fixedPoints:50}), []);
  const spend = {...reward,mode:"multiplier" as const,design:{...reward.design,incrementMinor:100_000,pointsPerIncrement:10}};
  assert.deepEqual(previewBenefitBlockingIssues(spend), []);
  for (const value of [0, -1, 1.5, NaN, Infinity, Number.MAX_SAFE_INTEGER + 1]) {
    assert.ok(previewBenefitBlockingIssues({...spend,design:{...spend.design,incrementMinor:value}}).includes("loyalty-zero"));
    assert.ok(previewBenefitBlockingIssues({...spend,design:{...spend.design,pointsPerIncrement:value}}).includes("loyalty-zero"));
  }
  assert.ok(previewBenefitBlockingIssues({...spend,design:{...spend.design,repeatEnabled:true}}).includes("loyalty-zero"));
});
