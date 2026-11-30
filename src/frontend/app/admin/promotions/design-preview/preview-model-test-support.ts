/**
 * TOOBA-PROMOTION-P0 — کمک‌تابع‌های مشترک فایل‌های تست مدل پیش‌نمایش.
 * فقط برای تست؛ هیچ رفتار تولیدی تغییر نمی‌دهد.
 */
import assert from "node:assert/strict";

import { previewCart, PREVIEW_CAMPAIGNS } from "./preview-fixtures.ts";
import { previewCartFacts, previewCartSubtotal, previewNewPredicate } from "./preview-model.ts";
import type { PreviewCampaign, PreviewFundingSplit, PreviewLineSelector, PreviewReward } from "./preview-model.ts";

export const campaignById = (id: string): PreviewCampaign => {
  const found = PREVIEW_CAMPAIGNS.find((campaign) => campaign.id === id);
  assert.ok(found, `campaign ${id} must exist`);
  return found;
};

export const rewardById = (campaign: PreviewCampaign, id: string): PreviewReward => {
  const found = campaign.rewards.find((reward) => reward.id === id);
  assert.ok(found, `reward ${id} must exist on ${campaign.id}`);
  return found;
};

export const setPredicate = (id: string, field: "offerId" | "brandId" | "categoryId", values: string[]) => {
  const predicate = previewNewPredicate(field, id);
  predicate.value = { kind: "set", values };
  return predicate;
};

export const fixedReward = (
  id: string,
  amountMinor: number,
  target: PreviewLineSelector,
  funding: PreviewFundingSplit,
): PreviewReward => ({ id, kind: "line-fixed", amountMinor, capMinor: null, target, funding }) as PreviewReward;

export const rewardContext = (cartId: string, couponCode: string | null = null) => {
  const cart = previewCart(cartId);
  return {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, couponCode),
  };
};
