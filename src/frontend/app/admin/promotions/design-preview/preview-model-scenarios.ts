/**
 * TOOBA-S11-A FINAL UI PREVIEW — 20 labeled, internally consistent simulator scenarios.
 * They are fixtures for design review only: no evaluation engine, no write, no hold.
 */
import type { PromotionSimulatorMessages } from "../../../../lib/i18n/promotion-simulator-messages.ts";
import type { PromotionPreviewMessages } from "../../../../lib/i18n/promotion-preview-messages.ts";

export type ScenarioKey = keyof PromotionSimulatorMessages | keyof PromotionPreviewMessages;
export type ScenarioTruth = "true" | "false" | "unknown";

export type ScenarioBasketLine = { offerId: string; variantId: string; sellerId: string; quantity: number; unit: "piece" | "kg"; unitPriceMinor: number };
type ScenarioCartLine = { offerId: string; quantity: number; sellerId: string; unitPriceMinor: number };
export type ScenarioCustomer = { id: string; labels: { "lang-fa": string; "lang-en": string }; segment: string; membership: string };
export type ScenarioCondition = { key: ScenarioKey; state: ScenarioTruth };
export type ScenarioApplied = { key: ScenarioKey; amountMinor: number; kind: "payable" | "special" | "direct" | "shipping" | "gift" | "cashback" | "points"; detailKey?: ScenarioKey };
export type ScenarioRejected = { key: ScenarioKey; reasonKey: ScenarioKey };
export type ScenarioLimitEffect = { key: ScenarioKey; stateKey: ScenarioKey };

export type ScenarioFinancial = {
  subtotalMinor: number;
  specialReductionMinor: number;
  directDiscountMinor: number;
  shippingBaseMinor: number;
  shippingDiscountMinor: number;
  payableBeforeTaxMinor: number;
};

export type ScenarioResult = {
  conditions: ScenarioCondition[];
  eligible: ScenarioKey[];
  applied: ScenarioApplied[];
  rejected: ScenarioRejected[];
  limits: ScenarioLimitEffect[];
  funding: Array<{ partyType: "platform" | "seller" | "partner"; amountMinor: number }>;
  gift?: { options: number; unavailable: number; selected: number };
  cashback?: { amountMinor: number; state: "pending" | "released" };
  points?: number;
  financial: ScenarioFinancial;
  pendingNote?: ScenarioKey;
};

export type PreviewScenario = {
  id: string;
  titleKey: ScenarioKey;
  descKey: ScenarioKey;
  customerId: string;
  market: string;
  channel: string;
  basket: ScenarioBasketLine[];
  shipping: { method: string; costMinor: number; quote: "known" | "unknown" };
  coupon: string;
  unknownFacts: string[];
  comboEnabled: boolean;
  result: ScenarioResult;
};

export const PREVIEW_SCENARIO_CUSTOMERS: readonly ScenarioCustomer[] = [
  { id: "cust-regular", labels: { "lang-fa": "مشتری عادی", "lang-en": "Regular customer" }, segment: "new", membership: "basic" },
  { id: "cust-wholesale", labels: { "lang-fa": "خریدار عمده", "lang-en": "Wholesale buyer" }, segment: "b2b", membership: "silver" },
  { id: "cust-unknown", labels: { "lang-fa": "مشتری با سابقهٔ نامشخص", "lang-en": "Customer with unknown history" }, segment: "new", membership: "basic" },
];

export function scenarioFinancial(
  subtotalMinor: number, specialReductionMinor: number, directDiscountMinor: number,
  shippingBaseMinor: number, shippingDiscountMinor: number,
): ScenarioFinancial {
  return {
    subtotalMinor, specialReductionMinor, directDiscountMinor, shippingBaseMinor, shippingDiscountMinor,
    payableBeforeTaxMinor: subtotalMinor - specialReductionMinor - directDiscountMinor + shippingBaseMinor - shippingDiscountMinor,
  };
}

const line = (offerId: string, variantId: string, sellerId: string, quantity: number, unit: "piece" | "kg", unitPriceMinor: number): ScenarioBasketLine =>
  ({ offerId, variantId, sellerId, quantity, unit, unitPriceMinor });

const base = (id: string, titleKey: ScenarioKey, descKey: ScenarioKey, result: ScenarioResult, basket: ScenarioBasketLine[], over: Partial<PreviewScenario> = {}): PreviewScenario => ({
  id, titleKey, descKey, customerId: "cust-regular", market: "IR", channel: "web",
  basket, shipping: { method: "standard", costMinor: 0, quote: "known" },
  coupon: "", unknownFacts: [], comboEnabled: false, result, ...over,
});

const noReject = { rejected: [] as ScenarioRejected[], limits: [] as ScenarioLimitEffect[] };

export const PREVIEW_SCENARIOS: readonly PreviewScenario[] = [
  base("sc01", "sc01", "sc01d", {
    conditions: [{ key: "condBrand", state: "true" }], eligible: ["familyPercentage"],
    applied: [{ key: "familyPercentage", amountMinor: 400_000, kind: "direct" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 400_000 }], financial: scenarioFinancial(2_000_000, 0, 400_000, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 2, "piece", 1_000_000)]),
  base("sc02", "sc02", "sc02d", {
    conditions: [{ key: "condQuantity", state: "true" }], eligible: ["familyFixed"],
    applied: [{ key: "familyFixed", amountMinor: 300_000, kind: "direct", detailKey: "basisPerUnit" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 300_000 }], financial: scenarioFinancial(1_500_000, 0, 300_000, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 15, "piece", 100_000)]),
  base("sc03", "sc03", "sc03d", {
    conditions: [{ key: "condQuantity", state: "true" }], eligible: ["familyFixed"],
    applied: [{ key: "familyFixed", amountMinor: 20_000, kind: "direct", detailKey: "basisTotal" }], ...noReject,
    funding: [{ partyType: "seller", amountMinor: 20_000 }], financial: scenarioFinancial(1_500_000, 0, 20_000, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 15, "piece", 100_000)]),
  base("sc04", "sc04", "sc04d", {
    conditions: [{ key: "condBrand", state: "true" }], eligible: ["familySetPrice"],
    applied: [{ key: "familySetPrice", amountMinor: 60_000, kind: "special" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 60_000 }], financial: scenarioFinancial(300_000, 60_000, 0, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 3, "piece", 100_000)]),
  base("sc05", "sc05", "sc05d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familySetPrice"],
    applied: [{ key: "familySetPrice", amountMinor: 100_000, kind: "special", detailKey: "spFixedBundle" }], ...noReject,
    funding: [{ partyType: "seller", amountMinor: 100_000 }], financial: scenarioFinancial(280_000, 100_000, 0, 0, 0),
    pendingNote: "spChooseCount",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 100_000), line("offer-3", "variant-2", "seller-1", 2, "piece", 50_000), line("offer-5", "variant-3", "seller-1", 1, "piece", 80_000)]),
  base("sc06", "sc06", "sc06d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familySetPrice"],
    applied: [], rejected: [{ key: "familySetPrice", reasonKey: "reasonUnknown" }], limits: [],
    funding: [], financial: scenarioFinancial(280_000, 0, 0, 0, 0),
    pendingNote: "spIncomplete",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 100_000), line("offer-3", "variant-2", "seller-1", 2, "piece", 50_000)],
  { comboEnabled: false, unknownFacts: ["variant-3"] }),
  base("sc07", "sc07", "sc07d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyGiftProduct"],
    applied: [{ key: "familyGiftProduct", amountMinor: 0, kind: "gift", detailKey: "giftPickProduct" }], ...noReject,
    funding: [], financial: scenarioFinancial(1_200_000, 0, 0, 0, 0),
    pendingNote: "fundingGiftCostPending",
  }, [line("offer-2", "variant-2", "seller-2", 1, "piece", 1_200_000)]),
  base("sc08", "sc08", "sc08d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyGiftBundle"],
    applied: [{ key: "familyGiftBundle", amountMinor: 0, kind: "gift", detailKey: "giftBundlePick" }], ...noReject,
    funding: [], financial: scenarioFinancial(1_400_000, 0, 0, 0, 0), pendingNote: "fundingGiftCostPending",
  }, [line("offer-2", "variant-2", "seller-2", 1, "piece", 1_400_000)]),
  base("sc09", "sc09", "sc09d", {
    conditions: [{ key: "condGroup", state: "true" }], eligible: ["familyGiftChoice"],
    applied: [{ key: "familyGiftChoice", amountMinor: 0, kind: "gift", detailKey: "giftChoiceGrid" }], ...noReject,
    funding: [], gift: { options: 5, unavailable: 1, selected: 2 }, financial: scenarioFinancial(900_000, 0, 0, 0, 0),
    pendingNote: "giftChoicePending",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 900_000)], { customerId: "cust-wholesale" }),
  base("sc10", "sc10", "sc10d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyShipping"],
    applied: [{ key: "familyShipping", amountMinor: 40_000, kind: "shipping" }], ...noReject,
    funding: [{ partyType: "seller", amountMinor: 40_000 }],
    financial: scenarioFinancial(1_000_000, 0, 0, 80_000, 40_000),
  }, [line("offer-2", "variant-2", "seller-2", 1, "piece", 1_000_000)], { shipping: { method: "express", costMinor: 80_000, quote: "known" } }),
  base("sc11", "sc11", "sc11d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyCashback"],
    applied: [{ key: "familyCashback", amountMinor: 0, kind: "cashback" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 400_000 }], cashback: { amountMinor: 400_000, state: "pending" },
    financial: scenarioFinancial(5_000_000, 0, 1_000_000, 0, 0), pendingNote: "cbPendingPolicies",
  }, [line("offer-1", "variant-1", "seller-1", 5, "piece", 1_000_000)]),
  base("sc12", "sc12", "sc12d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyLoyalty"],
    applied: [{ key: "familyLoyalty", amountMinor: 0, kind: "points" }], ...noReject,
    funding: [], points: 350, financial: scenarioFinancial(3_500_000, 0, 0, 0, 0), pendingNote: "lpP2",
  }, [line("offer-2", "variant-2", "seller-2", 1, "piece", 3_500_000)]),
  base("sc13", "sc13", "sc13d", {
    conditions: [{ key: "condBrand", state: "true" }], eligible: ["familyPercentage"],
    applied: [{ key: "familyPercentage", amountMinor: 200_000, kind: "direct" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 50_000 }, { partyType: "seller", amountMinor: 150_000 }],
    financial: scenarioFinancial(1_000_000, 0, 200_000, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 1_000_000)]),
  base("sc14", "sc14", "sc14d", {
    conditions: [{ key: "condBrand", state: "true" }], eligible: [],
    applied: [], rejected: [{ key: "familyPercentage", reasonKey: "reasonBudget" }],
    limits: [{ key: "limitsExceededBudget", stateKey: "limitsReject" }], funding: [],
    financial: scenarioFinancial(800_000, 0, 0, 0, 0), pendingNote: "limitsPolicyPending",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 800_000)]),
  base("sc15", "sc15", "sc15d", {
    conditions: [{ key: "condGroup", state: "true" }], eligible: [],
    applied: [], rejected: [{ key: "familyPercentage", reasonKey: "reasonUsage" }],
    limits: [{ key: "limitsExceededCustomer", stateKey: "limitsPartial" }], funding: [],
    financial: scenarioFinancial(900_000, 0, 0, 0, 0), pendingNote: "limitsPolicyPending",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 900_000)], { customerId: "cust-wholesale" }),
  base("sc16", "sc16", "sc16d", {
    conditions: [{ key: "condFirstPurchase", state: "unknown" }], eligible: [],
    applied: [], rejected: [{ key: "familyPercentage", reasonKey: "reasonUnknown" }], limits: [], funding: [],
    financial: scenarioFinancial(1_000_000, 0, 0, 0, 0),
  }, [line("offer-2", "variant-2", "seller-1", 1, "piece", 1_000_000)], { customerId: "cust-unknown", unknownFacts: ["firstPurchase"] }),
  base("sc17", "sc17", "sc17d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyPercentage"],
    applied: [{ key: "familyPercentage", amountMinor: 500_000, kind: "direct", detailKey: "targetCartPlatform" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 500_000 }], financial: scenarioFinancial(5_000_000, 0, 500_000, 0, 0),
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 3_000_000), line("offer-2", "variant-2", "seller-2", 1, "piece", 2_000_000)]),
  base("sc18", "sc18", "sc18d", {
    conditions: [{ key: "condCartAmount", state: "true" }], eligible: ["familyPercentage"],
    applied: [{ key: "familyPercentage", amountMinor: 150_000, kind: "direct" }], ...noReject,
    funding: [{ partyType: "platform", amountMinor: 150_000 }], financial: scenarioFinancial(1_500_000, 0, 150_000, 0, 0),
    pendingNote: "combinablePending",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 1_500_000)], { comboEnabled: true }),
  base("sc19", "sc19", "sc19d", {
    conditions: [{ key: "condQuantity", state: "true" }], eligible: ["familyGiftProduct"],
    applied: [{ key: "familyGiftProduct", amountMinor: 0, kind: "gift", detailKey: "repeatTimes" }], ...noReject,
    funding: [], gift: { options: 1, unavailable: 0, selected: 3 },
    financial: scenarioFinancial(900_000, 0, 0, 0, 0), pendingNote: "repeatHint",
  }, [line("offer-4", "variant-3", "seller-2", 90, "piece", 10_000)]),
  base("sc20", "sc20", "sc20d", {
    conditions: [{ key: "condBrand", state: "true" }], eligible: ["familySetPrice"],
    applied: [{ key: "familySetPrice", amountMinor: 99_000, kind: "special" }], ...noReject,
    funding: [{ partyType: "seller", amountMinor: 99_000 }], financial: scenarioFinancial(100_000, 99_000, 0, 0, 0),
    pendingNote: "spAbnormalPending",
  }, [line("offer-1", "variant-1", "seller-1", 1, "piece", 100_000)]),
];

export function previewScenarioById(id: string): PreviewScenario | null {
  return PREVIEW_SCENARIOS.find((scenario) => scenario.id === id) ?? null;
}

/** Inputs signature used only to flag a stale sample result after the reviewer edits the fixture. */
export function previewScenarioSignature(inputs: {
  customerId: string; market: string; channel: string; coupon: string; comboEnabled: boolean;
  unknownFacts: readonly string[]; shipping: { method: string; costMinor: number; quote: string };
  basket: ReadonlyArray<{ offerId: string; quantity: number; sellerId: string; unitPriceMinor: number }>;
}): string {
  return JSON.stringify({
    customerId: inputs.customerId, market: inputs.market, channel: inputs.channel, coupon: inputs.coupon,
    comboEnabled: inputs.comboEnabled, unknownFacts: [...inputs.unknownFacts].sort(),
    shipping: [inputs.shipping.method, inputs.shipping.costMinor, inputs.shipping.quote],
    basket: inputs.basket.map((line) => [line.offerId, line.quantity, line.sellerId, line.unitPriceMinor]),
  });
}

export function previewScenarioInputs(scenario: PreviewScenario) {
  return {
    customerId: scenario.customerId, market: scenario.market, channel: scenario.channel, coupon: scenario.coupon,
    comboEnabled: scenario.comboEnabled, unknownFacts: scenario.unknownFacts, shipping: scenario.shipping, basket: scenario.basket,
  };
}
