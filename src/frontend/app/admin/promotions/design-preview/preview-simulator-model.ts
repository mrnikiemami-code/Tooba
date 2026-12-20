/** Bridge sample inputs to the existing canonical preview evaluator. Never uses fixture results. */
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import { PREVIEW_NOW_ISO, PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import { PREVIEW_FACT_FIELDS, type PreviewFactField } from "./preview-model-conditions.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import { previewCampaignRules } from "./preview-model-campaign.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";
import { previewCart } from "./preview-fixtures-carts.ts";
import { PREVIEW_SCENARIO_CUSTOMERS, previewScenarioInputs } from "./preview-model-scenarios.ts";
import { previewSimulate, previewSimulatedFundingByParty } from "./preview-model-simulation.ts";

export type PreviewSimulatorInputs = ReturnType<typeof previewScenarioInputs> & { paymentMethod: string };
export type PreviewSimulatorBlocker = "invalid-limits" | "currency" | "customer-target" | "item-selection" | "shipping" | "basket";
export function previewSimulatorEvaluate(campaign: PreviewCampaign, inputs: PreviewSimulatorInputs, edition: PreviewEdition, limitsInvalid = false) {
  const blocked = (reason: PreviewSimulatorBlocker) => ({ status: "blocked" as const, reason });
  if (limitsInvalid) return blocked("invalid-limits");
  if ((campaign.currencyCode ?? PREVIEW_STORE_CURRENCY) !== PREVIEW_STORE_CURRENCY) return blocked("currency");
  // The sample customers cannot establish the membership of a live selection/exclusion set.
  const target = campaign.targetCustomers;
  if (target && (target.mode === "selected" || target.exclude.rules.length > 0)) return blocked("customer-target");
  // Likewise, never claim current membership of a real server selection from a sample basket.
  if (previewCampaignRules(campaign).some(rule => rule.itemScope?.mode === "direct" &&
    [rule.itemScope.direct.offerSet, rule.itemScope.direct.productSet, rule.itemScope.direct.variantSet, rule.itemScope.direct.serverSelection]
      .some(set => (set?.memberCount ?? 0) > 0))) return blocked("item-selection");
  if (inputs.shipping.quote !== "known" || !Number.isFinite(inputs.shipping.costMinor) || inputs.shipping.costMinor < 0) return blocked("shipping");
  if (!inputs.basket.length || inputs.basket.some(line => !PREVIEW_OFFERS.some(offer => offer.id === line.offerId)
    || !Number.isFinite(line.quantity) || line.quantity <= 0 || !Number.isSafeInteger(line.unitPriceMinor) || line.unitPriceMinor < 0)) return blocked("basket");

  const customer = PREVIEW_SCENARIO_CUSTOMERS.find(row => row.id === inputs.customerId);
  if (!customer) return blocked("customer-target");
  const regular = customer.id === "cust-regular";
  const unknown = new Set<PreviewFactField>(PREVIEW_FACT_FIELDS.filter(field => inputs.unknownFacts.includes(field.id)).map(field => field.id));
  if (inputs.unknownFacts.some(field => field.startsWith("variant-"))) unknown.add("variantId");
  // No fictional purchase history for a wholesale customer or one with unknown history.
  if (!regular) for (const field of ["firstPurchase", "lifetimeOrderCount", "lifetimeSpend"] as const) unknown.add(field);
  if (!inputs.paymentMethod) unknown.add("paymentMethod");
  const nowIso = Number.isFinite(Date.parse(campaign.validFrom)) ? campaign.validFrom : PREVIEW_NOW_ISO;
  const day = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"][new Date(nowIso).getUTCDay()]!;
  const cart: PreviewCartFixture = {
    ...previewCart("cart-single"),
    id: "cart-simulator",
    lines: inputs.basket.map((line, index) => {
      const offer = PREVIEW_OFFERS.find(row => row.id === line.offerId)!;
      return {
        id: "sim-line-" + index, offerId: line.offerId, variantId: line.variantId,
        categoryId: offer.categoryId, brandId: offer.brandId, sellerPartyId: line.sellerId,
        unitPriceMinor: line.unitPriceMinor, quantity: line.quantity, titles: offer.labels,
      };
    }),
    shippingCostMinor: inputs.shipping.costMinor, shippingMethod: inputs.shipping.method,
    market: inputs.market === "IR" ? "iran" : inputs.market === "AE" ? "uae" : inputs.market,
    salesChannel: inputs.channel, paymentMethod: inputs.paymentMethod,
    customerSegment: customer.segment, membershipTier: customer.membership,
    firstPurchase: regular, lifetimeOrderCount: 0, lifetimeSpendMinor: 0,
    dayOfWeek: day, organizationPartyIds: [],
  };
  if (!regular) unknown.add("organizationPartyId");
  // Tests the draft at its start date as if active, never changing draft status or writing anything.
  const result = previewSimulate({ campaigns: [{ ...campaign, status: "active" }], cart, edition,
    couponCode: inputs.coupon || null, nowIso, unknownFields: [...unknown] });
  return { status: "evaluated" as const, result, summary: previewSimulatedFundingByParty(result), nowIso };
}
