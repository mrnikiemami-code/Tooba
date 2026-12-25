import assert from "node:assert/strict";
import { test } from "node:test";
import { giftReferenceEditAccess, giftReferenceRowEditable } from "./preview-gift-reference-authority.ts";
import { previewFundingContextOf, type PreviewFundingPlanV2 } from "./preview-funding-model.ts";

const seller = "11111111-1111-4111-8111-111111111111";
const sellerPlan: PreviewFundingPlanV2 = { version: 2, mode: "seller", allocations: [
  { id: "seller", partyType: "seller", partyId: seller, shareBps: 10000, shareRaw: "100" },
] };
const shared: PreviewFundingPlanV2 = { version: 2, mode: "shared", allocations: [
  { id: "platform", partyType: "platform", partyId: "platform", shareBps: 4000, shareRaw: "40" },
  { id: "seller", partyType: "seller", partyId: seller, shareBps: 6000, shareRaw: "60" },
] };

test("F04-05 reference editing follows the effective benefit funding, not unrelated platform funds", () => {
  const context = previewFundingContextOf("marketplace-platform", null, false, true);
  const campaign = { fundingPlanV2: shared, benefitFundingV2: { gift: sellerPlan } };
  assert.equal(giftReferenceEditAccess(campaign, "other", context, "admin"), "all");
  assert.equal(giftReferenceEditAccess(campaign, "gift", context, "admin"), "none");
  assert.equal(giftReferenceEditAccess(campaign, "gift", context, "seller", seller), "none");
  const owner = { ownerSellerId: seller, fundingPlanV2: sellerPlan };
  const ownerContext = previewFundingContextOf("marketplace-seller", seller, false, true);
  const access = giftReferenceEditAccess(owner, "gift", ownerContext, "seller", seller);
  assert.equal(access, "own");
  assert.equal(giftReferenceRowEditable(access, seller, seller), true);
  assert.equal(giftReferenceRowEditable(access, seller, "foreign"), false);
  assert.equal(giftReferenceEditAccess(owner, "gift", ownerContext, "admin"), "none");
});
